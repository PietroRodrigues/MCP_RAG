using Microsoft.Data.Sqlite;
using RAG.Infrastructure.Persistence;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class SqliteDatabaseTests
{
    [Fact]
    public async Task OpenConnection_configura_WAL_busy_timeout_e_foreign_keys()
    {
        await using var temporary = new TemporaryDatabase();

        await using var connection = await temporary.Database.OpenConnectionAsync();

        Assert.Equal("wal", await ReadStringAsync(connection, "PRAGMA journal_mode;"));
        Assert.Equal("5000", await ReadStringAsync(connection, "PRAGMA busy_timeout;"));
        Assert.Equal("1", await ReadStringAsync(connection, "PRAGMA foreign_keys;"));
    }

    [Fact]
    public async Task Busy_timeout_configurável_e_aplicado_na_conexão()
    {
        await using var temporary = new TemporaryDatabase(busyTimeoutMilliseconds: 1_234);

        await using var connection = await temporary.Database.OpenConnectionAsync();

        Assert.Equal(1_234, temporary.Database.BusyTimeoutMilliseconds);
        Assert.Equal("1234", await ReadStringAsync(connection, "PRAGMA busy_timeout;"));
    }

    [Fact]
    public void Constructor_cria_diretorio_inexistente_e_caminho_absoluto()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rag-database-tests", Guid.NewGuid().ToString("N"));
        var databasePath = Path.Combine(directory, "rag.db");

        try
        {
            var database = new SqliteDatabase(databasePath);

            Assert.True(Directory.Exists(directory));
            Assert.Equal(Path.GetFullPath(databasePath), database.DatabasePath);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_com_caminho_vazio_lança_exceção(string databasePath)
    {
        Assert.ThrowsAny<ArgumentException>(() => new SqliteDatabase(databasePath));
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_desfaz_alterações_quando_a_acão_falha()
    {
        await using var temporary = new TemporaryDatabase();
        await new SchemaInitializer(temporary.Database).InitializeAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => temporary.Database.ExecuteInTransactionAsync<int>(
            async (connection, transaction) =>
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "INSERT INTO memories (memory_id, category, content, scope, confidence, importance, status, provenance, version, created_at, updated_at) VALUES ($id, 0, 'x', 's', 0.5, 0.5, 0, 0, 1, 'a', 'a');";
                command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
                await command.ExecuteNonQueryAsync();

                throw new InvalidOperationException("falha simulada");
            }));

        await using var verification = temporary.Database.OpenConnection();
        Assert.Equal("0", await ReadStringAsync(verification, "SELECT COUNT(1) FROM memories;"));
    }

    private static async Task<string> ReadStringAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var result = await command.ExecuteScalarAsync();
        return result?.ToString() ?? string.Empty;
    }
}
