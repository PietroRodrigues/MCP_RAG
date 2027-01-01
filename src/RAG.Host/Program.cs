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

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.SectionName));
builder.Services.Configure<RagAuthenticationOptions>(builder.Configuration.GetSection(RagAuthenticationOptions.SectionName));

var ragOptions = builder.Configuration.GetSection(RagOptions.SectionName).Get<RagOptions>() ?? new RagOptions();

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
    return;
}

app.UseRagSecurity();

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
    try { await next(); }
    finally { McpRequestIdentity.Set(null); }
});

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
    Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
    await server.RunAsync(cancellation.Token);
}

public partial class Program;
