using RAG.Domain.Enums;
using RAG.Domain.Exceptions;

namespace RAG.Domain.Entities;

/// <summary>
/// Documento descoberto em fonte local autorizada, com rastreabilidade até o arquivo de origem.
/// </summary>
public sealed class Document
{
    private const int MaxPathLength = 1_024;
    private const int MaxHashLength = 128;

    private Document(
        Guid id,
        Guid sourceId,
        string path,
        DocumentKind kind,
        DocumentStatus status,
        string contentHash,
        int chunkCount,
        string? failureReason,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        SourceId = sourceId;
        Path = path;
        Kind = kind;
        Status = status;
        ContentHash = contentHash;
        ChunkCount = chunkCount;
        FailureReason = failureReason;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid SourceId { get; }

    /// <summary>Caminho relativo à raiz autorizada da fonte.</summary>
    public string Path { get; }

    public DocumentKind Kind { get; }

    public DocumentStatus Status { get; }

    /// <summary>Hash do conteúdo, usado para detecção incremental de alterações.</summary>
    public string ContentHash { get; }

    public int ChunkCount { get; }

    public string? FailureReason { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Cria um documento recém-descoberto, no estado <see cref="DocumentStatus.Pending"/>.</summary>
    public static Document Create(
        Guid id,
        Guid sourceId,
        string path,
        DocumentKind kind,
        string contentHash,
        DateTimeOffset utcNow)
    {
        if (id == Guid.Empty)
        {
            throw new DomainRuleException("Documento exige identificador.");
        }

        if (sourceId == Guid.Empty)
        {
            throw new DomainRuleException("Documento exige fonte de origem.");
        }

        ArgumentNullException.ThrowIfNull(path);

        var normalized = path.Trim();

        if (normalized.Length == 0)
        {
            throw new DomainRuleException("Documento exige caminho de origem.");
        }

        if (normalized.Length > MaxPathLength)
        {
            throw new DomainRuleException($"Caminho do documento excede {MaxPathLength} caracteres.");
        }

        if (System.IO.Path.IsPathRooted(normalized))
        {
            throw new DomainRuleException("Caminho do documento deve ser relativo à raiz autorizada.");
        }

        if (normalized.Contains("..", StringComparison.Ordinal))
        {
            throw new DomainRuleException("Caminho do documento não pode conter segmentos de retorno.");
        }

        ArgumentNullException.ThrowIfNull(contentHash);

        if (string.IsNullOrWhiteSpace(contentHash))
        {
            throw new DomainRuleException("Documento exige hash de conteúdo.");
        }

        if (contentHash.Length > MaxHashLength)
        {
            throw new DomainRuleException($"Hash de conteúdo excede {MaxHashLength} caracteres.");
        }

        return new Document(id, sourceId, normalized, kind, DocumentStatus.Pending, contentHash.Trim(), 0, null, utcNow, utcNow);
    }

    /// <summary>Reconstitui um documento persistido. Uso restrito à camada de persistência.</summary>
    public static Document Restore(
        Guid id,
        Guid sourceId,
        string path,
        DocumentKind kind,
        DocumentStatus status,
        string contentHash,
        int chunkCount,
        string? failureReason,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt) =>
        new(id, sourceId, path, kind, status, contentHash, chunkCount, failureReason, createdAt, updatedAt);

    /// <summary>Registra indexação concluída com a quantidade de fragmentos gerados.</summary>
    public Document MarkIndexed(int chunkCount, DateTimeOffset utcNow)
    {
        if (chunkCount < 0)
        {
            throw new DomainRuleException("Quantidade de fragmentos não pode ser negativa.");
        }

        return new Document(Id, SourceId, Path, Kind, DocumentStatus.Indexed, ContentHash, chunkCount, null, CreatedAt, utcNow);
    }

    /// <summary>Registra documento ausente na reconciliação periódica.</summary>
    public Document MarkMissing(DateTimeOffset utcNow) =>
        new(Id, SourceId, Path, Kind, DocumentStatus.Missing, ContentHash, ChunkCount, null, CreatedAt, utcNow);

    /// <summary>Registra falha de processamento, preservando o motivo para nova tentativa.</summary>
    public Document MarkFailed(string reason, DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(reason);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainRuleException("Falha de processamento exige motivo.");
        }

        return new Document(Id, SourceId, Path, Kind, DocumentStatus.Failed, ContentHash, ChunkCount, reason.Trim(), CreatedAt, utcNow);
    }
}
