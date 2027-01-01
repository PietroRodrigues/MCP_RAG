using System.Security.Claims;
using RAG.Infrastructure.Security.Tokens;
using RAG.Infrastructure.Security.Tokens.Models;

namespace RAG.Infrastructure.Security.Tokens;

/// <summary>
/// Valida tokens consultando o store por ID embutido no token (sem varredura).
/// </summary>
public sealed class TokenValidator
{
    private readonly TokenGenerator _generator;
    private readonly ITokenStore _store;

    public TokenValidator(TokenGenerator generator, ITokenStore store)
    {
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public async Task<TokenClaims?> ValidateAsync(string? authorizationHeader, CancellationToken cancellationToken = default)
    {
        var token = ExtractBearerToken(authorizationHeader);
        if (token is null)
            return null;

        if (!_generator.ValidateSignatureAndExpiry(token, out _))
            return null;

        if (!_generator.TryReadCredentialId(token, out var credentialId))
            return null;

        var credential = await _store.GetByIdAsync(credentialId, cancellationToken);
        if (credential is null)
            return null;

        if (credential.IsRevoked)
            return null;

        if (credential.ExpiresAt is not null && credential.ExpiresAt <= DateTimeOffset.UtcNow)
            return null;

        var computedHash = TokenGenerator.HashTokenForVerification(token, credential.Salt);
        if (!TokenGenerator.FixedTimeEqualsBase64(computedHash, credential.TokenHash))
            return null;

        await _store.RecordUsageAsync(credential.Id, cancellationToken);

        return new TokenClaims
        {
            CredentialId = credential.Id,
            Identity = credential.Identity,
            Scopes = credential.Scopes.AsReadOnly(),
            Permissions = credential.Permissions.AsReadOnly(),
            IssuedAt = new DateTimeOffset(credential.CreatedAt.UtcDateTime).ToUnixTimeSeconds(),
            ExpiresAt = credential.ExpiresAt?.ToUnixTimeSeconds() ?? 0
        };
    }

    private static string? ExtractBearerToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return null;

        const string bearerPrefix = "Bearer ";
        if (!authorizationHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var token = authorizationHeader[bearerPrefix.Length..].Trim();
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }
}

