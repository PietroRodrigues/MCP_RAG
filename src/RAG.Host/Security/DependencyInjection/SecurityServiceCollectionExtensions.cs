using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Authentication;
using RAG.Host.Security.Authorization;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Configuration.Validation;
using RAG.Host.Security.Middleware;
using RAG.Host.Security.OriginValidation;
using RAG.Infrastructure.Security.Tokens;
using RAG.Infrastructure.Persistence;

namespace RAG.Host.Security.DependencyInjection;

/// <summary>
/// Registra serviços de segurança do RAG Host.
/// </summary>
public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddRagSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<RagAuthenticationOptions>()
            .Bind(configuration.GetSection(RagAuthenticationOptions.SectionName))
            .ValidateOnStart()
            .Services.AddSingleton<IValidateOptions<RagAuthenticationOptions>, RagSecurityOptionsValidator>();

        // Rede (Fase 7): modo LAN nunca sobe com configuração insegura (fail-fast no startup).
        services.AddOptions<RAG.Host.Configuration.RagNetworkOptions>()
            .Bind(configuration.GetSection("Rag:Network"))
            .ValidateOnStart()
            .Services.AddSingleton<IValidateOptions<RAG.Host.Configuration.RagNetworkOptions>, RagNetworkOptionsValidator>();

        services.AddSingleton<TokenGenerator>(serviceProvider =>
        {
            var auth = serviceProvider.GetRequiredService<IOptions<RagAuthenticationOptions>>().Value;

            var key = !string.IsNullOrWhiteSpace(auth.SigningKeyBase64)
                ? Convert.FromBase64String(auth.SigningKeyBase64)
                : TokenGenerator.DeriveLocalMachineSigningKey();

            return new TokenGenerator(key, auth.TokenExpirationHours);
        });
        services.AddSingleton<ITokenStore, SqliteTokenStore>();
        services.AddScoped<TokenValidator>();
        services.AddSingleton<IOriginValidator, OriginValidator>();

        services.AddAuthentication(options =>
        {
            options.DefaultScheme = HarnessAuthenticationHandler.SchemeName;
            options.DefaultAuthenticateScheme = HarnessAuthenticationHandler.SchemeName;
            options.DefaultChallengeScheme = HarnessAuthenticationHandler.SchemeName;
        })
        .AddScheme<AuthenticationSchemeOptions, HarnessAuthenticationHandler>(
            HarnessAuthenticationHandler.SchemeName, _ => { });

        services.AddAuthorizationBuilder()
            .AddPolicy(HarnessPolicies.Authenticated, p => p.RequireAuthenticatedUser())
            .AddPolicy(HarnessPolicies.MemoryRead, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:read"))
            .AddPolicy(HarnessPolicies.MemoryWrite, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:write"))
            .AddPolicy(HarnessPolicies.MemoryDelete, p => p.RequireAuthenticatedUser().RequireClaim("permission", "memory:delete"))
            .AddPolicy(HarnessPolicies.DocumentRead, p => p.RequireAuthenticatedUser().RequireClaim("permission", "document:read"))
            .AddPolicy(HarnessPolicies.SourceAdmin, p => p.RequireAuthenticatedUser().RequireClaim("permission", "source:admin"))
            .AddPolicy(HarnessPolicies.CredentialAdmin, p => p.RequireAuthenticatedUser().RequireClaim("permission", "credential:admin"));

        services.AddSingleton<IAuthorizationHandler, HarnessScopeHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessPermissionHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessAdminHandler>();
        services.AddSingleton<IAuthorizationHandler, HarnessMcpToolHandler>();

        services.AddHostedService<CredentialSchemaInitializer>();
        return services;
    }

    /// <summary>
    /// Pipeline HTTP: HostValidation -> DnsRebinding -> OriginValidation -> Auth -> AuthZ.
    /// </summary>
    public static IApplicationBuilder UseRagSecurity(this IApplicationBuilder app)
    {
        app.UseMiddleware<HostValidationMiddleware>();
        app.UseMiddleware<DnsRebindingProtectionMiddleware>();
        app.UseMiddleware<OriginValidationMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        return app;
    }
}

/// <summary>
/// Garante schema de credenciais no SQLite.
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
            CREATE UNIQUE INDEX IF NOT EXISTS ux_harness_credentials_token_hash ON harness_credentials(token_hash);
            CREATE INDEX IF NOT EXISTS ix_harness_credentials_revoked_expires ON harness_credentials(is_revoked, expires_at);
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

