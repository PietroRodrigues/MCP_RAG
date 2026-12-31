using RAG.Domain.Contracts;

namespace RAG.Infrastructure.Identifiers;

/// <summary>Gerador de identificadores baseado em GUID.</summary>
public sealed class GuidIdGenerator : IIdGenerator
{
    public Guid NewId() => Guid.NewGuid();
}
