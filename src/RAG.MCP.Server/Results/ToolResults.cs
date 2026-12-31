using RAG.Domain.Enums;

namespace RAG.MCP.Server.Results;

/// <summary>Resultado de <c>memory_save</c>: gravação, consolidação ou rejeição por ruído.</summary>
public sealed record MemorySaveResult(
    bool Success,
    Guid? MemoryId,
    MemoryCategory? Category,
    MemoryStatus? Status,
    string? Reason);

/// <summary>Resultado de <c>memory_update</c> e <c>memory_forget</c>.</summary>
public sealed record MemoryMutationResult(bool Success, Guid? MemoryId, int? Version, string? Reason);

/// <summary>Item de memória devolvido ao Harness, com proveniência explícita.</summary>
public sealed record MemorySearchItem(
    Guid MemoryId,
    MemoryCategory Category,
    string Content,
    string Scope,
    MemoryStatus Status,
    double Confidence,
    Provenance Provenance,
    DateTimeOffset UpdatedAt,
    double Score);

/// <summary>Resultado de <c>memory_search</c>.</summary>
public sealed record MemorySearchResult(string Scope, IReadOnlyList<MemorySearchItem> Items, int Count);

/// <summary>Resultado de <c>memory_retrieve</c>.</summary>
public sealed record MemoryRetrieveResult(MemorySearchItem Memory);

/// <summary>Documento listado como contexto de projeto (metadados, sem conteúdo integral).</summary>
public sealed record DocumentContextItem(
    Guid DocumentId,
    string Path,
    DocumentKind Kind,
    DocumentStatus Status,
    int ChunkCount,
    DateTimeOffset UpdatedAt);

/// <summary>Resultado de <c>memory_context</c>: memórias vigentes e documentos do escopo.</summary>
public sealed record MemoryContextResult(
    string Scope,
    IReadOnlyList<MemorySearchItem> Memories,
    IReadOnlyList<DocumentContextItem> Documents,
    int Count);

/// <summary>Fragmento recuperado, com rastreabilidade até a fonte original.</summary>
public sealed record ChunkSearchItem(
    Guid ChunkId,
    Guid DocumentId,
    string SourcePath,
    string Text,
    double Score,
    DateTimeOffset UpdatedAt);

/// <summary>Resultado de <c>rag_search</c>.</summary>
public sealed record RagSearchResult(string Scope, IReadOnlyList<ChunkSearchItem> Items, int Count);

/// <summary>Resultado de <c>rag_get_source</c>: metadados e fragmentos de um documento.</summary>
public sealed record RagSourceResult(
    Guid DocumentId,
    string Path,
    DocumentKind Kind,
    DocumentStatus Status,
    int ChunkCount,
    IReadOnlyList<ChunkSearchItem> Chunks);
