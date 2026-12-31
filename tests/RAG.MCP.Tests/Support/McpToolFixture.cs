using RAG.Application.UseCases;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;
using RAG.Ingestion;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;
using RAG.MCP.Server.Options;
using RAG.MCP.Server.Tools;
using RAG.Memory;

namespace RAG.MCP.Tests.Support;

/// <summary>
/// Fixture das ferramentas MCP: banco temporário com schema aplicado, stores reais,
/// pipeline de ingestão e opções de limite próprias para os testes.
/// </summary>
internal sealed class McpToolFixture : IAsyncDisposable
{
    private readonly string _directory;
    private readonly string _databasePath;
    private readonly string _sourceRoot;

    public McpToolFixture(int maxResultsCeiling = 50, int maxContentLength = 20_000, IScopeAuthorizer? authorizer = null)
    {
        _directory = Path.Combine(Path.GetTempPath(), "rag-mcp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _databasePath = Path.Combine(_directory, "rag.db");
        _sourceRoot = Path.Combine(_directory, "fonte");
        Directory.CreateDirectory(_sourceRoot);

        Clock = new FixedClock(DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00"));
        EmbeddingProvider = new HashingEmbeddingProvider();

        Database = new SqliteDatabase(_databasePath);
        SourceStore = new SqliteSourceStore(Database);
        DocumentStore = new SqliteDocumentStore(Database);
        MemoryStore = new SqliteMemoryStore(Database, Clock, EmbeddingProvider);
        Retrieval = new SqliteRetrievalStore(Database, EmbeddingProvider, Clock, maxResultsCeiling);

        Options = new McpToolOptions { MaxResultsCeiling = maxResultsCeiling, MaxContentLength = maxContentLength };

        SaveMemory = new SaveMemoryUseCase(new MemoryPipeline(MemoryStore, Retrieval, new GuidIdGenerator(), Clock));
        UpdateMemory = new UpdateMemoryUseCase(MemoryStore, Clock);
        ForgetMemory = new ForgetMemoryUseCase(MemoryStore);

        Authorizer = authorizer ?? new DelegateScopeAuthorizer(allowed: true);

        MemoryTools = new MemoryTools(SaveMemory, UpdateMemory, ForgetMemory, MemoryStore, Retrieval, DocumentStore, Authorizer, Options);
        RagTools = new RagTools(Retrieval, DocumentStore, Authorizer, Options);

        Ingestion = new IngestionPipeline(
            SourceStore,
            DocumentStore,
            new GuidIdGenerator(),
            Clock,
            EmbeddingProvider,
            ChunkingPolicy.Create(maxCharacters: 200, overlapCharacters: 20));
    }

    public ProjectScope Scope { get; } = ProjectScope.Create("MCP_RAG");

    public SqliteDatabase Database { get; }

    public HashingEmbeddingProvider EmbeddingProvider { get; }

    public FixedClock Clock { get; }

    public SaveMemoryUseCase SaveMemory { get; }

    public UpdateMemoryUseCase UpdateMemory { get; }

    public ForgetMemoryUseCase ForgetMemory { get; }

    public SqliteSourceStore SourceStore { get; }

    public SqliteDocumentStore DocumentStore { get; }

    public SqliteMemoryStore MemoryStore { get; }

    public SqliteRetrievalStore Retrieval { get; }

    public McpToolOptions Options { get; }

    public IScopeAuthorizer Authorizer { get; }

    public MemoryTools MemoryTools { get; }

    public RagTools RagTools { get; }

    public IngestionPipeline Ingestion { get; }

    public Task InitializeAsync() => new SchemaInitializer(Database).InitializeAsync();

    public async Task<Source> AddAuthorizedSourceAsync()
    {
        var source = Source.Create(Guid.NewGuid(), _sourceRoot, Scope, Clock.UtcNow).Authorize(Clock.UtcNow);
        await SourceStore.AddAsync(source);
        return source;
    }

    public string WriteSourceFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(_sourceRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return fullPath;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Diretório temporário pode ficar em uso por um instante.
        }

        await Task.CompletedTask;
    }
}
