using RAG.Domain.Enums;

namespace RAG.Domain.Entities;

/// <summary>
/// Registro imutável do histórico de uma memória, permitindo auditoria e reversão (seção 5 do ArquiteturaBase).
/// </summary>
public sealed record MemoryVersion(
    Guid MemoryId,
    int Version,
    string Content,
    MemoryStatus Status,
    double Confidence,
    string? Reason,
    string Actor,
    DateTimeOffset RecordedAt);
