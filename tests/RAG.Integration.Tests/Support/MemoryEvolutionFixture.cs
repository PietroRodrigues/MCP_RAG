using RAG.Domain.ValueObjects;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;
using RAG.Memory;

namespace RAG.Integration.Tests.Support;

/// <summary>
/// Fixture da memória evolutiva: banco temporário com schema aplicado, store de memórias,
/// store de recuperação e pipeline configurado com os limiares default.
/// </summary>
internal sealed class MemoryEvolutionFixture : IAsyncDisposable
{
    private readonly TemporaryDatabase _database = new();

    public MemoryEvolutionFixture()
    {
        Clock = new FixedClock(DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00"));
        EmbeddingProvider = new HashingEmbeddingProvider();

        MemoryStore = new SqliteMemoryStore(_database.Database, Clock, EmbeddingProvider);
        Retrieval = new SqliteRetrievalStore(_database.Database, EmbeddingProvider, Clock);
        Pipeline = new MemoryPipeline(MemoryStore, Retrieval, new GuidIdGenerator(), Clock);
    }

    public ProjectScope Scope { get; } = ProjectScope.Create("MCP_RAG");

    public FixedClock Clock { get; }

    public HashingEmbeddingProvider EmbeddingProvider { get; }

    public SqliteMemoryStore MemoryStore { get; }

    public SqliteRetrievalStore Retrieval { get; }

    public MemoryPipeline Pipeline { get; }

    public Task InitializeAsync() => new SchemaInitializer(_database.Database).InitializeAsync();

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();
}
