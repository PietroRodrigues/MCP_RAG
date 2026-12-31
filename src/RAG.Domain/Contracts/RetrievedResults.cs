using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>Fragmento recuperado, com rastreabilidade até a fonte original (seção 7 do ArquiteturaBase).</summary>
public sealed record RetrievedChunk(
    Guid ChunkId,
    Guid DocumentId,
    string SourcePath,
    string Text,
    double Score,
    DateTimeOffset UpdatedAt);

/// <summary>Memória recuperada, com metadados obrigatórios para resposta ao Harness.</summary>
public sealed record RetrievedMemory(
    Guid MemoryId,
    MemoryCategory Category,
    string Content,
    ProjectScope Scope,
    MemoryStatus Status,
    double Confidence,
    Provenance Provenance,
    DateTimeOffset UpdatedAt,
    double Score);
