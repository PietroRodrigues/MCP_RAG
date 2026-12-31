namespace RAG.Domain.Entities;

/// <summary>
/// Estado de varredura de uma fonte local, usado para auditoria e recuperação após falhas
/// (seção 6 do ArquiteturaBase). O processamento é incremental por hash de conteúdo,
/// de modo que a retomada não depende de cursor.
/// </summary>
public sealed record IngestionState(
    Guid SourceId,
    DateTimeOffset? LastScanAt,
    string? LastError,
    DateTimeOffset UpdatedAt);
