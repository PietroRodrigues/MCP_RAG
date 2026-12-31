using RAG.Domain.Contracts;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Persistence;

namespace RAG.Integration.Tests.Support;

/// <summary>
/// Fixture de persistência: banco temporário com schema aplicado, relógio determinístico
/// e store pronto para uso nos testes de integração.
/// </summary>
internal sealed class MemoryStoreFixture : IAsyncDisposable
{
    private const string BaseTime = "2026-12-31T09:00:00.0000000+00:00";

    private readonly TemporaryDatabase _temporary = new();

    public MemoryStoreFixture()
    {
        Clock = new FixedClock(DateTimeOffset.Parse(BaseTime, null, System.Globalization.DateTimeStyles.RoundtripKind));
        EmbeddingProvider = new HashingEmbeddingProvider();
        Store = new SqliteMemoryStore(_temporary.Database, Clock, EmbeddingProvider);
    }

    public SqliteDatabase Database => _temporary.Database;

    public SqliteMemoryStore Store { get; }

    public HashingEmbeddingProvider EmbeddingProvider { get; }

    public FixedClock Clock { get; }

    public Task InitializeAsync() => new SchemaInitializer(_temporary.Database).InitializeAsync();

    public async ValueTask DisposeAsync() => await _temporary.DisposeAsync();
}
