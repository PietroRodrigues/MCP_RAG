namespace RAG.Domain.Contracts;

/// <summary>
/// Leases de exclusão mútua para ingestão. A aquisição é atômica e respeita expiração,
/// permitindo recuperação automática após queda de processo (seção 9 do ArquiteturaBase).
/// </summary>
public interface IIngestionLockStore
{
    /// <summary>
    /// Tenta adquirir o lease. Retorna <c>false</c> quando outro proprietário ainda o mantém válido.
    /// </summary>
    Task<bool> TryAcquireAsync(string lockKey, string ownerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    /// <summary>Libera o lease somente quando o proprietário informado é o atual.</summary>
    Task ReleaseAsync(string lockKey, string ownerId, CancellationToken cancellationToken = default);
}
