namespace RAG.Domain.Entities;

/// <summary>
/// Lease de exclusão mútua para processamento de ingestão, evitando trabalho duplicado
/// entre execuções concorrentes (seção 9 do ArquiteturaBase).
/// </summary>
public sealed record IngestionLock(
    string LockKey,
    string OwnerId,
    DateTimeOffset AcquiredAt,
    DateTimeOffset ExpiresAt);
