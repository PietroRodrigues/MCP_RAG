using RAG.Domain.Enums;

namespace RAG.Domain.Entities;

/// <summary>Vínculo entre duas memórias do mesmo escopo, registrado durante a consolidação.</summary>
public sealed record MemoryLink(Guid MemoryId, Guid RelatedMemoryId, MemoryLinkKind Kind, DateTimeOffset CreatedAt);
