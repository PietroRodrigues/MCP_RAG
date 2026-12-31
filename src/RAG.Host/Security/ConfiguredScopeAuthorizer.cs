using RAG.Domain.Contracts;
using RAG.Domain.ValueObjects;
using RAG.Host.Configuration;

namespace RAG.Host.Security;

/// <summary>
/// Autorização por escopo baseada em configuração (seção 11 do ArquiteturaBase).
/// Com <c>Enabled = false</c> (padrão local) todos os escopos são permitidos; com ele ativado,
/// apenas identidades configuradas acessam os escopos listados para si.
/// </summary>
public sealed class ConfiguredScopeAuthorizer : IScopeAuthorizer
{
    private readonly RagAuthorizationOptions _options;

    public ConfiguredScopeAuthorizer(RagAuthorizationOptions options) =>
        _options = options ?? throw new ArgumentNullException(nameof(options));

    public Task<bool> IsAllowedAsync(string? identity, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (!_options.Enabled)
        {
            return Task.FromResult(true);
        }

        if (string.IsNullOrWhiteSpace(identity))
        {
            return Task.FromResult(false);
        }

        if (!_options.Identities.TryGetValue(identity.Trim(), out var scopes))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(scopes.Any(
            authorized => string.Equals(authorized?.Trim(), scope.Name, StringComparison.OrdinalIgnoreCase)));
    }
}
