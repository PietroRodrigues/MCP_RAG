using RAG.Domain.Contracts;
using RAG.Domain.ValueObjects;
using RAG.Host.Configuration;
using RAG.MCP.Server.Tools;

namespace RAG.Host.Security;

/// <summary>
/// Autorização por escopo.
/// - Se autenticado por token: identidade/escopo vêm do principal autenticado (claims). Argumentos não são confiáveis.
/// - Se autenticação desabilitada: usa modo legado (Rag:Authorization) ou permite local.
/// </summary>
public sealed class ConfiguredScopeAuthorizer : IScopeAuthorizer
{
    private readonly RagAuthorizationOptions _options;

    public ConfiguredScopeAuthorizer(RagAuthorizationOptions options) =>
        _options = options ?? throw new ArgumentNullException(nameof(options));

    public Task<bool> IsAllowedAsync(string? identity, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        // Fonte única: contexto autenticado.
        if (McpRequestIdentity.IsAuthenticated)
        {
            var allowedByScope = McpRequestIdentity.HasScope(scope.Name);
            // identidade do argumento é ignorada propositalmente
            return Task.FromResult(allowedByScope);
        }

        // Modo legado/configurado (sem autenticação por token)
        if (!_options.Enabled)
            return Task.FromResult(true);

        if (string.IsNullOrWhiteSpace(identity))
            return Task.FromResult(false);

        if (!_options.Identities.TryGetValue(identity.Trim(), out var configuredScopes))
            return Task.FromResult(false);

        var allowed = configuredScopes.Any(
            authorized => string.Equals(authorized?.Trim(), scope.Name, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(allowed);
    }
}
