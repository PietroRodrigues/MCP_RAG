using System.Security.Cryptography;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Tokens.Models;

namespace RAG.Host.Security.Tokens;

/// <summary>
/// Valida tokens de requisições HTTP consultando o store e verificando assinatura/expiração/revogação.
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

    /// <summary>
    /// Valida um token completo: estrutura, assinatura, existência no store, revogação, expiração.
    /// Retorna claims se válido, null se inválido.
    /// </summary>
    public async Task<TokenClaims?> ValidateAsync(string? authorizationHeader, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return null;

        // Extrai token do header "Bearer <token>"
        var token = ExtractBearerToken(authorizationHeader);
        if (string.IsNullOrWhiteSpace(token))
            return null;

        // 1. Valida estrutura e assinatura
        if (!_generator.ValidateTokenStructure(token, out var structuralClaims) || structuralClaims is null)
            return null;

        // 2. Busca credencial pelo hash do token
        var tokenHash = TokenGenerator.HashTokenForVerification(token, structuralClaims.CredentialId == Guid.Empty ? "" : "");
        // Nota: precisamos do salt para calcular o hash correto. 
        // Como o token não carrega o salt, precisamos buscar TODAS as credenciais e testar.
        // Otimização: armazenar prefixo do token no banco para busca direta.
        
        // Busca por prefixo do token (primeiros 16 chars do random part)
        var tokenParts = token.Split('.');
        if (tokenParts.Length < 2) return null;
        var randomPrefix = tokenParts[1][..Math.Min(16, tokenParts[1].Length)];

        var credentials = await _store.ListAsync(cancellationToken);
        HarnessCredential? matchedCredential = null;

        foreach (var cred in credentials)
        {
            // Verifica se o token corresponde a esta credencial
            var testHash = TokenGenerator.HashTokenForVerification(token, cred.Salt);
            if (CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(testHash),
                Convert.FromBase64String(cred.TokenHash)))
            {
                matchedCredential = cred;
                break;
            }
        }

        if (matchedCredential is null)
            return null;

        // 3. Verifica revogação
        if (matchedCredential.IsRevoked)
            return null;

        // 4. Verifica expiração
        if (matchedCredential.ExpiresAt is not null && matchedCredential.ExpiresAt <= DateTimeOffset.UtcNow)
            return null;

        // 5. Credencial válida - registra uso e retorna claims
        await _store.RecordUsageAsync(matchedCredential.Id, cancellationToken);

        return new TokenClaims
        {
            CredentialId = matchedCredential.Id,
            Identity = matchedCredential.Identity,
            Scopes = matchedCredential.Scopes.AsReadOnly(),
            Permissions = matchedCredential.Permissions.AsReadOnly(),
            IssuedAt = matchedCredential.CreatedAt.ToUnixTimeSeconds(),
            ExpiresAt = matchedCredential.ExpiresAt?.ToUnixTimeSeconds() ?? 0
        };
    }

    /// <summary>
    /// Validação rápida apenas por hash (para uso interno onde já se tem a credencial).
    /// </summary>
    public async Task<TokenClaims?> ValidateCredentialAsync(HarnessCredential credential, CancellationToken cancellationToken = default)
    {
        if (credential.IsRevoked)
            return null;

        if (credential.ExpiresAt is not null && credential.ExpiresAt <= DateTimeOffset.UtcNow)
            return null;

        await _store.RecordUsageAsync(credential.Id, cancellationToken);

        return new TokenClaims
        {
            CredentialId = credential.Id,
            Identity = credential.Identity,
            Scopes = credential.Scopes.AsReadOnly(),
            Permissions = credential.Permissions.AsReadOnly(),
            IssuedAt = credential.CreatedAt.ToUnixTimeSeconds(),
            ExpiresAt = credential.ExpiresAt?.ToUnixTimeSeconds() ?? 0
        };
    }

    private static string? ExtractBearerToken(string authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return null;

        const string bearerPrefix = "Bearer ";
        if (authorizationHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return authorizationHeader[bearerPrefix.Length..].Trim();
        }

        return null;
    }
}