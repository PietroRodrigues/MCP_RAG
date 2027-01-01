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
using RAG.Host.Security.DependencyInjection;
using RAG.Infrastructure.Persistence;
using RAG.MCP.Server;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.SectionName));

var ragOptions = builder.Configuration.GetSection(RagOptions.SectionName).Get<RagOptions>() ?? new RagOptions();

if (IsStdioTransport(ragOptions.Transport))
{
    // Em STDIO o stdout pertence exclusivamente ao protocolo JSON-RPC: todos os logs vão para stderr.
    builder.Logging.Services.Configure<Microsoft.Extensions.Logging.Console.ConsoleLoggerOptions>(
        options => options.LogToStandardErrorThreshold = Microsoft.Extensions.Logging.LogLevel.Trace);
}

// Passa a configuração para registrar serviços de segurança
builder.Services.AddRagServices(ragOptions, builder.Configuration);
builder.Services.AddRagObservability(ragOptions.Observability);

var mcpBuilder = builder.Services.AddMcpServer().AddRagMcpTools();

// O transporte HTTP é registrado apenas no modo HTTP: no STDIO o Kestrel nem chega a iniciar.
if (!IsStdioTransport(ragOptions.Transport))
{
    mcpBuilder = mcpBuilder.WithHttpTransport();
}

var app = builder.Build();

// Garante o schema local antes de atender requisições ou iniciar o protocolo.
await app.Services.GetRequiredService<SchemaInitializer>().InitializeAsync();
app.Logger.LogInformation("Schema local verificado em {DatabasePath}.", ragOptions.DatabasePath);

if (IsStdioTransport(ragOptions.Transport))
{
    // No modo STDIO o Kestrel não é iniciado: RunAsync não é chamado e o canal de protocolo fica exclusivo.
    await RunStdioAsync(app.Services, app.Logger, ragOptions);
    return;
}

// Pipeline de segurança HTTP: HostValidation -> DnsRebinding -> OriginValidation -> Auth -> AuthZ
app.UseRagSecurity();

app.MapGet("/health", (IOptions<RagOptions> options) => Results.Ok(new
{
    status = "ok",
    service = "rag-memory",
    version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
    transport = "http",
    mcpEndpoint = options.Value.McpEndpoint,
    databasePath = options.Value.DatabasePath,
    embeddingsProvider = options.Value.Embeddings.Provider,
    maxResults = options.Value.Retrieval.MaxResults,
}));

// Readiness check - verifica se MCP endpoint está respondendo
app.MapGet("/ready", async (HttpContext ctx, IServiceProvider sp) =>
{
    try
    {
        // Verifica se consegue acessar o banco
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

app.MapMcp(ragOptions.McpEndpoint);

app.Run();

static bool IsStdioTransport(string? transport) =>
    string.Equals(transport?.Trim(), "stdio", StringComparison.OrdinalIgnoreCase);

static async Task RunStdioAsync(IServiceProvider serviceProvider, ILogger logger, RagOptions options)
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

// Necessário para que WebApplicationFactory consiga referenciar o ponto de entrada nos testes de host.
public partial class Program;
