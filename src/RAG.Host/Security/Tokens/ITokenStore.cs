using RAG.Host.Security.Tokens.Models;

namespace RAG.Host.Security.Tokens;

/// <summary>
/// Armazenamento persistente de credenciais de Harness.
/// </summary>
public interface ITokenStore
{
    /// <summary>
    /// Cria uma nova credencial.
    /// </summary>
    Task<HarnessCredential> CreateAsync(HarnessCredential credential, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtém credencial por ID.
    /// </summary>
    Task<HarnessCredential?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtém credencial pelo hash do token.
    /// </summary>
    Task<HarnessCredential?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Obtém credencial pela identidade.
    /// </summary>
    Task<HarnessCredential?> GetByIdentityAsync(string identity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lista todas as credenciais.
    /// </summary>
    Task<IReadOnlyList<HarnessCredential>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Atualiza uma credencial existente.
    /// </summary>
    Task UpdateAsync(HarnessCredential credential, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revoga uma credencial.
    /// </summary>
    Task RevokeAsync(Guid id, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Remove uma credencial (apenas para limpeza admin).
    /// </summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra uso da credencial (atualiza LastUsedAt).
    /// </summary>
    Task RecordUsageAsync(Guid id, CancellationToken cancellationToken = default);
}