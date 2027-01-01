using Alma.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RAG.Domain.Contracts;
using RAG.Host.Composition;
using RAG.Host.Configuration;
using RAG.Host.Observability;
using RAG.Host.Security.Authorization;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.DependencyInjection;
using RAG.Infrastructure.Persistence;
using RAG.MCP.Server;
using RAG.MCP.Server.Tools;

namespace RAG.Host.Hosting;

/// <summary>
/// Bootstrap compartilhado do host RAG: montado uma única vez e reutilizado pelo transporte
/// interativo (RAG.Host) e pelo serviço de background (Alma.Service), evitando duplicação de
/// composition root (doc, seção 17).
/// Suporta encerramento gracioso via evento de IPC local quando configurado (Alma.Service).
/// </summary>
public static class RagHostRunner
{
    public static async Task<int> RunAsync(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Chave de assinatura protegida via DPAPI (Fase 7): carregada do cofre do usuário quando
        // não configurada explicitamente; nunca persistida em texto claro.
        if (string.IsNullOrWhiteSpace(builder.Configuration["Rag:Authentication:SigningKeyBase64"]))
        {
            var protectedKey = RAG.Infrastructure.Security.SigningKeyProtector.LoadBase64();
            if (!string.IsNullOrWhiteSpace(protectedKey))
            {
                builder.Configuration["Rag:Authentication:SigningKeyBase64"] = protectedKey;
            }
        }

        builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.SectionName));
        builder.Services.Configure<RagAuthenticationOptions>(builder.Configuration.GetSection(RagAuthenticationOptions.SectionName));

        var ragOptions = builder.Configuration.GetSection(RagOptions.SectionName).Get<RagOptions>() ?? new RagOptions();
        var networkOptions = builder.Configuration.GetSection("Rag:Network").Get<RagNetworkOptions>() ?? new RagNetworkOptions();
        var networkAuthRequired = builder.Configuration.GetSection(RagAuthenticationOptions.SectionName).Get<RagAuthenticationOptions>() ?? new RagAuthenticationOptions();

        if (IsLanMode(networkOptions) && !networkAuthRequired.Enabled)
        {
            throw new InvalidOperationException(
                "Acesso em rede local exige autenticação habilitada (Rag:Authentication:Enabled=true). " +
                "O serviço NÃO inicia exposto à rede sem credenciais obrigatórias.");
        }

        if (IsLanMode(networkOptions))
        {
            ConfigureLanKestrel(builder, networkOptions);
            builder.Services.AddRateLimiter(limiterOptions =>
            {
                limiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                limiterOptions.AddPolicy("rag-global", context =>
                    System.Threading.RateLimiting.RateLimitPartition.GetTokenBucketLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new System.Threading.RateLimiting.TokenBucketRateLimiterOptions
                        {
                            TokenLimit = networkOptions.RateLimitBurst,
                            TokensPerPeriod = networkOptions.RateLimitPerSecond,
                            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                            QueueLimit = 0,
                        }));
            });
        }

        if (IsStdioTransport(ragOptions.Transport))
        {
            builder.Logging.Services.Configure<Microsoft.Extensions.Logging.Console.ConsoleLoggerOptions>(
                options => options.LogToStandardErrorThreshold = Microsoft.Extensions.Logging.LogLevel.Trace);
        }

        builder.Services.AddRagServices(ragOptions, builder.Configuration);
        builder.Services.AddRagObservability(ragOptions.Observability);

        var mcpBuilder = builder.Services.AddMcpServer().AddRagMcpTools();

        if (!IsStdioTransport(ragOptions.Transport))
        {
            mcpBuilder = mcpBuilder.WithHttpTransport();
        }

        var app = builder.Build();

        var resolvedAuthOptions = app.Services.GetRequiredService<IOptions<RagAuthenticationOptions>>().Value;

        await app.Services.GetRequiredService<SchemaInitializer>().InitializeAsync();
        app.Logger.LogInformation("Schema local verificado em {DatabasePath}.", ragOptions.DatabasePath);

        if (IsStdioTransport(ragOptions.Transport))
        {
            await RunStdioAsync(app.Services, app.Logger, ragOptions);
            return 0;
        }

        app.UseRagSecurity();

        if (IsLanMode(networkOptions))
        {
            app.UseRateLimiter();
        }

        // Exige autenticação para qualquer acesso ao endpoint MCP quando auth habilitada (defesa em profundidade).
        if (resolvedAuthOptions.Enabled)
        {
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments(ragOptions.McpEndpoint)
                    && context.User?.Identity?.IsAuthenticated != true)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.Headers.WWWAuthenticate = "Bearer realm=\"ALMA-MCP\"";
                    return;
                }

                await next();
            });
        }

        // Propaga identidade autenticada para o contexto das tools MCP (fonte única; sem confiar em args).
        app.Use(async (context, next) =>
        {
            McpRequestIdentity.Set(context.User);
            try
            {
                await next();
            }
            finally
            {
                McpRequestIdentity.Set(null);
            }
        });

        app.MapGet("/health", (IOptions<RagOptions> options) => Results.Ok(new
        {
            status = "ok",
            service = "rag-memory",
            version = typeof(RagHostRunner).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
            transport = "http",
            mcpEndpoint = options.Value.McpEndpoint,
            databasePath = options.Value.DatabasePath,
            embeddingsProvider = options.Value.Embeddings.Provider,
            maxResults = options.Value.Retrieval.MaxResults,
        }));

        app.MapGet("/ready", async (HttpContext ctx, IServiceProvider sp) =>
        {
            try
            {
                var db = sp.GetRequiredService<RAG.Infrastructure.Persistence.SqliteDatabase>();
                await using var conn = await db.OpenConnectionAsync(ctx.RequestAborted);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT 1;";
                await cmd.ExecuteScalarAsync(ctx.RequestAborted);
                return Results.Ok(new { status = "ready", mcpEndpoint = ragOptions.McpEndpoint });
            }
            catch (Exception ex)
            {
                return Results.Problem(title: "Service not ready", detail: ex.Message, statusCode: 503);
            }
        });

        var mcpEndpoint = app.MapMcp(ragOptions.McpEndpoint);
        if (resolvedAuthOptions.Enabled)
        {
            mcpEndpoint.RequireAuthorization(HarnessPolicies.Authenticated);
        }

        using var shutdownCancellation = CreateShutdownCancellationSource(app.Logger);
        await app.RunAsync(shutdownCancellation.Token);
        return 0;
    }

    /// <summary>
    /// Quando executado pelo Alma.Service, encerra graciosamente ao receber o evento de IPC local
    /// (sinalizado pelo gerenciador de processos). Sem evento configurado, o lifetime padrão governa.
    /// </summary>
    private static CancellationTokenSource CreateShutdownCancellationSource(ILogger logger)
    {
        var cts = new CancellationTokenSource();
        var eventName = Environment.GetEnvironmentVariable(AlmaIpc.ShutdownEventEnvironmentVariable);

        if (string.IsNullOrWhiteSpace(eventName))
        {
            return cts;
        }

        _ = Task.Run(() =>
        {
            if (!OperatingSystem.IsWindows())
            {
                // Canal de shutdown por evento nomeado é Windows-only; lifetime padrão governa nas demais.
                return;
            }

            try
            {
                if (EventWaitHandle.OpenExisting(eventName).WaitOne())
                {
                    logger.LogInformation("Evento de encerramento gracioso recebido; finalizando serviço.");
                    cts.Cancel();
                }
            }
            catch (Exception exception) when (exception is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or System.Threading.AbandonedMutexException)
            {
                logger.LogWarning(exception, "Não foi possível aguardar o evento de shutdown '{EventName}'.", eventName);
            }
        });

        return cts;
    }

    private static bool IsStdioTransport(string? transport) =>
        string.Equals(transport?.Trim(), "stdio", StringComparison.OrdinalIgnoreCase);

    private static bool IsLanMode(RagNetworkOptions options) =>
        string.Equals(options.Mode?.Trim(), "lan", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Modo LAN: HTTPS obrigatório com certificado PFX e interface EXPLÍCITA — nunca 0.0.0.0 implícito.
    /// </summary>
    private static void ConfigureLanKestrel(WebApplicationBuilder builder, RagNetworkOptions options)
    {
        if (!System.Net.IPAddress.TryParse(options.Host.Trim(), out var address))
        {
            throw new InvalidOperationException($"Network:Host inválido para modo lan: '{options.Host}'.");
        }

        if (options.HttpsCertificatePath is null || !File.Exists(options.HttpsCertificatePath))
        {
            throw new InvalidOperationException("Network:Mode='lan' exige um certificado PFX existente (Network:HttpsCertificatePath).");
        }

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Listen(address, options.Port, listen =>
            {
                listen.UseHttps(options.HttpsCertificatePath, options.HttpsCertificatePassword);
            });
        });
    }

    private static async Task RunStdioAsync(IServiceProvider serviceProvider, ILogger logger, RagOptions options)
    {
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        var serverOptions = serviceProvider.GetRequiredService<IOptions<McpServerOptions>>().Value;
        logger.LogInformation("Servidor MCP em STDIO pronto (banco em {DatabasePath}).", options.DatabasePath);
        var transport = new StdioServerTransport(serverOptions, loggerFactory);
        var server = McpServer.Create(transport, serverOptions, loggerFactory, serviceProvider);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        await server.RunAsync(cancellation.Token);
    }
}
