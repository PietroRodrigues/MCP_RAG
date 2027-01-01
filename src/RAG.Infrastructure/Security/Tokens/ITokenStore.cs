using RAG.Infrastructure.Security.Tokens.Models;

namespace RAG.Infrastructure.Security.Tokens;

/// <summary>
/// Armazenamento persistente de credenciais de Harness.
/// </summary>
public interface ITokenStore
{
    Task<HarnessCredential> CreateAsync(HarnessCredential credential, CancellationToken cancellationToken = default);
    Task<HarnessCredential?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<HarnessCredential?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task<HarnessCredential?> GetByIdentityAsync(string identity, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HarnessCredential>> ListAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HarnessCredential>> ListActiveAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(HarnessCredential credential, CancellationToken cancellationToken = default);
    Task RevokeAsync(Guid id, string reason, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task RecordUsageAsync(Guid id, CancellationToken cancellationToken = default);
}

