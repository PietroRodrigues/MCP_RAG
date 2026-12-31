using RAG.Infrastructure.Persistence;

namespace RAG.Integration.Tests.Support;

/// <summary>Banco SQLite isolado em diretório temporário, removido ao final do teste.</summary>
internal sealed class TemporaryDatabase : IAsyncDisposable
{
    private readonly string _directory;

    public TemporaryDatabase(int busyTimeoutMilliseconds = 5_000)
    {
        _directory = Path.Combine(Path.GetTempPath(), "rag-integration-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        Database = new SqliteDatabase(Path.Combine(_directory, "rag.db"), busyTimeoutMilliseconds);
    }

    public SqliteDatabase Database { get; }

    public async ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Diretório temporário pode ficar em uso por um instante; falha é irrelevante para o teste.
        }

        await Task.CompletedTask;
    }
}
