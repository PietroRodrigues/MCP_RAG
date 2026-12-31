using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;
using RAG.Ingestion;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;

namespace RAG.Integration.Tests.Support;

/// <summary>
/// Fixture de recuperação: banco temporário com schema aplicado, fonte autorizada,
/// ingestão configurável e store de recuperação com teto de resultados próprio.
/// </summary>
internal sealed class RetrievalFixture : IAsyncDisposable
{
    private readonly TemporaryDatabase _database = new();
    private readonly string _root;

    public RetrievalFixture(int maxResultsCeiling = 50)
    {
        _root = Path.Combine(Path.GetTempPath(), "rag-recuperacao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        Clock = new FixedClock(DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00"));
        EmbeddingProvider = new HashingEmbeddingProvider();

        SourceStore = new SqliteSourceStore(_database.Database);
        DocumentStore = new SqliteDocumentStore(_database.Database);
        MemoryStore = new SqliteMemoryStore(_database.Database, Clock, EmbeddingProvider);
        Retrieval = new SqliteRetrievalStore(_database.Database, EmbeddingProvider, Clock, maxResultsCeiling);

        Ingestion = new IngestionPipeline(
            SourceStore,
            DocumentStore,
            new GuidIdGenerator(),
            Clock,
            EmbeddingProvider,
            ChunkingPolicy.Create(maxCharacters: 200, overlapCharacters: 20));
    }

    public ProjectScope Scope { get; } = ProjectScope.Create("MCP_RAG");

    public string Root => _root;

    public FixedClock Clock { get; }

    public HashingEmbeddingProvider EmbeddingProvider { get; }

    public SqliteSourceStore SourceStore { get; }

    public SqliteDocumentStore DocumentStore { get; }

    public SqliteMemoryStore MemoryStore { get; }

    public SqliteRetrievalStore Retrieval { get; }

    public IngestionPipeline Ingestion { get; }

    public Task InitializeAsync() => new SchemaInitializer(_database.Database).InitializeAsync();

    public async Task<Source> AddAuthorizedSourceAsync()
    {
        var source = Source.Create(Guid.NewGuid(), _root, Scope, Clock.UtcNow).Authorize(Clock.UtcNow);
        await SourceStore.AddAsync(source);
        return source;
    }

    public string WriteFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Diretório temporário pode ficar em uso por um instante.
        }

        await _database.DisposeAsync();
    }
}
