using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;
using RAG.Ingestion;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;

namespace RAG.Integration.Tests.Support;

/// <summary>
/// Fixture de ingestão: banco temporário com schema aplicado, diretório de fonte temporário,
/// relógio determinístico e pipeline configurado com política de fragmentação pequena.
/// </summary>
internal sealed class IngestionFixture : IAsyncDisposable
{
    private readonly TemporaryDatabase _database = new();
    private readonly string _root;

    public IngestionFixture()
    {
        _root = Path.Combine(Path.GetTempPath(), "rag-ingestao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        Clock = new FixedClock(DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00"));
        SourceStore = new SqliteSourceStore(_database.Database);
        DocumentStore = new SqliteDocumentStore(_database.Database);
        StateStore = new SqliteIngestionStateStore(_database.Database);
        LockStore = new SqliteIngestionLockStore(_database.Database, Clock);
        EmbeddingProvider = new HashingEmbeddingProvider();

        IdGenerator = new GuidIdGenerator();

        Pipeline = new IngestionPipeline(
            SourceStore,
            DocumentStore,
            IdGenerator,
            Clock,
            EmbeddingProvider,
            ChunkingPolicy.Create(maxCharacters: 200, overlapCharacters: 20));

        Coordinator = new IngestionCoordinator(
            SourceStore,
            LockStore,
            StateStore,
            Pipeline,
            IdGenerator,
            Clock);
    }

    public ProjectScope Scope { get; } = ProjectScope.Create("MCP_RAG");

    public string Root => _root;

    public FixedClock Clock { get; }

    public SqliteSourceStore SourceStore { get; }

    public SqliteDocumentStore DocumentStore { get; }

    public SqliteIngestionStateStore StateStore { get; }

    public SqliteIngestionLockStore LockStore { get; }

    public HashingEmbeddingProvider EmbeddingProvider { get; }

    public GuidIdGenerator IdGenerator { get; }

    public IngestionPipeline Pipeline { get; }

    public IngestionCoordinator Coordinator { get; }

    /// <summary>Aplica o schema antes do primeiro uso do pipeline.</summary>
    public Task InitializeAsync() => new SchemaInitializer(_database.Database).InitializeAsync();

    public async Task<Source> AddAuthorizedSourceAsync()
    {
        var source = Source.Create(Guid.NewGuid(), _root, Scope, Clock.UtcNow).Authorize(Clock.UtcNow);
        await SourceStore.AddAsync(source);
        return source;
    }

    public async Task<Source> AddUnauthorizedSourceAsync()
    {
        var source = Source.Create(Guid.NewGuid(), _root, Scope, Clock.UtcNow);
        await SourceStore.AddAsync(source);
        return source;
    }

    /// <summary>Fonte autorizada apontando para um diretório inexistente, para testar registro de falha.</summary>
    public async Task<Source> AddSourceWithMissingRootAsync()
    {
        var missingRoot = Path.Combine(Path.GetTempPath(), "rag-fonte-inexistente-" + Guid.NewGuid().ToString("N"));

        var source = Source.Create(Guid.NewGuid(), missingRoot, Scope, Clock.UtcNow).Authorize(Clock.UtcNow);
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
