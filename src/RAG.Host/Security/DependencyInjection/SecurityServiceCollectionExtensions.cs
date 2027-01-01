using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Authentication;
using RAG.Host.Security.Authorization;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Configuration.Validation;
using RAG.Host.Security.Middleware;
using RAG.Host.Security.OriginValidation;
using RAG.Host.Security.Tokens;
using RAG.Host.Security.Tokens.Models;
using RAG.Infrastructure.Persistence;

namespace RAG.Host.Security.DependencyInjection;

/// <summary>
/// Registra todos os serviços de segurança do RAG Host.
/// </summary>
public static class SecurityServiceCollectionExtensions
{
    /// <summary>
    /// Adiciona autenticação, autorização, validação HTTP e gerenciamento de tokens.
    /// </summary>
    public static IServiceCollection AddRagSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // 1. Configuração fortemente tipada com validação
        services.AddOptions<RagAuthenticationOptions>()
            .Bind(configuration.GetSection(RagAuthenticationOptions.SectionName))
            .ValidateOnStart()
            .Services.AddSingleton<IValidateOptions<RagAuthenticationOptions>, RagSecurityOptionsValidator>();

        // 2. Token Generator (singleton - stateless)
        services.AddSingleton<TokenGenerator>();

        // 3. Token Store (singleton - usa SqliteDatabase compartilhado)
        services.AddSingleton<ITokenStore, SqliteTokenStore>();

        // 4. Token Validator (scoped - usa store)
        services.AddScoped<TokenValidator>();

        // 5. Origin Validator (singleton)
        services.AddSingleton<IOriginValidator, OriginValidator>();

        // 6. Authentication Handler
        services.AddAuthentication(options =>
        {
            options.DefaultScheme = HarnessAuthenticationOptions.DefaultScheme;
            options.DefaultAuthenticateScheme = HarnessAuthenticationOptions.DefaultScheme;
            options.DefaultChallengeScheme = HarnessAuthenticationOptions.DefaultScheme;
        })
        .AddScheme<HarnessAuthenticationOptions, HarnessAuthenticationHandler>(
            HarnessAuthenticationOptions.DefaultScheme, 
            options => { });

        // 7. Authorization Handlers e Policies
        services.AddAuthorizationBuilder()
            .AddPolicy(HarnessPolicies.Authenticated, p => p.RequireAuthenticatedUser())
            .AddPolicy(HarnessPolicies.MemoryRead, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:read"))
            .AddPolicy(HarnessPolicies.MemoryWrite, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:write"))
            .AddPolicy(HarnessPolicies.MemoryDelete, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:delete"))
            .AddPolicy(HarnessPolicies.DocumentRead, p => p.RequireAuthenticatedUser().RequireClaim("permission", "document:read"))
            .AddPolicy(HarnessPolicies.SourceAdmin, p => p.RequireAuthenticatedUser().RequireClaim("permission", "source:admin"))
            .AddPolicy(HarnessPolicies.CredentialAdmin, p => p.RequireAuthenticatedUser().RequireClaim("permission", "credential:admin"));

        // Handlers para requisitos dinâmicos
        services.AddSingleton<IAuthorizationHandler, HarnessScopeHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessPermissionHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessAdminHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessMcpToolHandler>();

        // 8. Middlewares NÃO são registrados no DI - são adicionados via UseMiddleware no pipeline

        // 9. Inicialização de schema de credenciais (executa no startup)
        services.AddHostedService<CredentialSchemaInitializer>();

        return services;
    }

    /// <summary>
    /// Configura o pipeline HTTP com middlewares de segurança na ordem correta.
    /// Ordem: HostValidation -> DnsRebinding -> OriginValidation -> Authentication -> Authorization
    /// </summary>
    public static IApplicationBuilder UseRagSecurity(this IApplicationBuilder app)
    {
        // 1. Validação de Host (primeira linha de defesa)
        app.UseMiddleware<HostValidationMiddleware>();

        // 2. Proteção DNS Rebinding
        app.UseMiddleware<DnsRebindingProtectionMiddleware>();

        // 3. Validação de Origin
        app.UseMiddleware<OriginValidationMiddleware>();

        // 4. Autenticação e Autorização (standard ASP.NET Core)
        app.UseAuthentication();
        app.UseAuthorization();

        return app;
    }
}

/// <summary>
/// Hosted service que garante a existência da tabela de credenciais no banco.
/// </summary>
public sealed class CredentialSchemaInitializer : IHostedService
{
    private readonly SqliteDatabase _database;
    private readonly ILogger<CredentialSchemaInitializer> _logger;

    public CredentialSchemaInitializer(SqliteDatabase database, ILogger<CredentialSchemaInitializer> logger)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS harness_credentials (
                id TEXT PRIMARY KEY,
                identity TEXT NOT NULL,
                token_hash TEXT NOT NULL,
                salt TEXT NOT NULL,
                scopes TEXT NOT NULL DEFAULT '[]',
                permissions TEXT NOT NULL DEFAULT '[]',
                created_at TEXT NOT NULL,
                expires_at TEXT NULL,
                last_used_at TEXT NULL,
                is_revoked INTEGER NOT NULL DEFAULT 0,
                revocation_reason TEXT NULL,
                metadata TEXT NOT NULL DEFAULT '{}'
            );

            CREATE INDEX IF NOT EXISTS ix_harness_credentials_identity ON harness_credentials(identity);
            CREATE INDEX IF NOT EXISTS ix_harness_credentials_token_hash ON harness_credentials(token_hash);
            CREATE INDEX IF NOT EXISTS ix_harness_credentials_revoked ON harness_credentials(is_revoked);
            """;

        try
        {
            await _database.ExecuteTransactionAsync(async (connection, transaction) =>
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                await command.ExecuteNonQueryAsync(cancellationToken);
            }, cancellationToken);

            _logger.LogInformation("Schema de credenciais de Harness verificado/criado.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao inicializar schema de credenciais.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}