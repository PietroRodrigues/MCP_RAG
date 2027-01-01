using System.Text.Json.Serialization;

namespace RAG.Infrastructure.Security.Tokens.Models;

/// <summary>
/// Representa uma credencial de Harness armazenada.
/// O token em si NUNCA é salvo em texto puro - apenas o hash.
/// </summary>
public sealed class HarnessCredential
{
    /// <summary>
    /// Identificador único da credencial (UUID v7 ou similar).
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// Identidade amigável do Harness (ex: "opencode", "claude-code", "codex", "custom-harness").
    /// </summary>
    public required string Identity { get; init; }

    /// <summary>
    /// Hash do token (SHA-256, Base64). Nunca armazena o token em claro.
    /// </summary>
    public required string TokenHash { get; init; }

    /// <summary>
    /// Salt usado para o hash (Base64).
    /// </summary>
    public required string Salt { get; init; }

    /// <summary>
    /// Escopos/projetos autorizados para esta credencial.
    /// </summary>
    public required List<string> Scopes { get; init; } = new();

    /// <summary>
    /// Permissões concedidas.
    /// Valores padrão: "memory:read", "memory:write", "memory:delete", "document:read", "source:admin", "credential:admin".
    /// </summary>
    public required List<string> Permissions { get; init; } = new();

    /// <summary>
    /// Data de criação (UTC).
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Data de expiração (UTC). Null = não expira automaticamente.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>
    /// Data da última utilização (UTC).
    /// </summary>
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>
    /// Indica se a credencial foi revogada.
    /// </summary>
    public bool IsRevoked { get; set; }

    /// <summary>
    /// Motivo da revogação (se aplicável).
    /// </summary>
    public string? RevocationReason { get; set; }

    /// <summary>
    /// Metadados adicionais (ex: descrição, criador, tags).
    /// </summary>
    public Dictionary<string, string> Metadata { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Verifica se a credencial está ativa e válida.
    /// </summary>
    [JsonIgnore]
    public bool IsActive => !IsRevoked && (ExpiresAt is null || ExpiresAt > DateTimeOffset.UtcNow);

    /// <summary>
    /// Verifica se a credencial tem um escopo específico.
    /// </summary>
    public bool HasScope(string scope) => Scopes.Contains(scope, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Verifica se a credencial tem uma permissão específica.
    /// </summary>
    public bool HasPermission(string permission) => Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Claims extraídos de um token válido para uso na autorização.
/// </summary>
public sealed class TokenClaims
{
    /// <summary>
    /// ID da credencial (Guid).
    /// </summary>
    public required Guid CredentialId { get; init; }

    /// <summary>
    /// Identidade do Harness.
    /// </summary>
    public required string Identity { get; init; }

    /// <summary>
    /// Escopos autorizados.
    /// </summary>
    public required IReadOnlyList<string> Scopes { get; init; }

    /// <summary>
    /// Permissões concedidas.
    /// </summary>
    public required IReadOnlyList<string> Permissions { get; init; }

    /// <summary>
    /// Timestamp de emissão (Unix epoch).
    /// </summary>
    public required long IssuedAt { get; init; }

    /// <summary>
    /// Timestamp de expiração (Unix epoch). 0 = sem expiração.
    /// </summary>
    public required long ExpiresAt { get; init; }

    /// <summary>
    /// Verifica se o token expirou.
    /// </summary>
    public bool IsExpired => ExpiresAt > 0 && DateTimeOffset.FromUnixTimeSeconds(ExpiresAt) < DateTimeOffset.UtcNow;
}

