using Microsoft.Data.Sqlite;
using RAG.Infrastructure.Persistence;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class SchemaInitializerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task InitializeAsync_cria_estrutura_e_registra_migracao()
    {
        await using var temporary = new TemporaryDatabase();
        var initializer = new SchemaInitializer(temporary.Database);

        await initializer.InitializeAsync();
        await initializer.InitializeAsync(); // segunda execução deve ser idempotente

        await using var connection = temporary.Database.OpenConnection();

        Assert.Equal("5", await CountAsync(connection, "SELECT COUNT(1) FROM schema_migrations;"));

        foreach (var table in new[] { "sources", "documents", "chunks", "chunks_fts", "memories", "memories_fts", "memory_versions", "memory_links", "ingestion_state", "ingestion_locks", "audit_log" })
        {
            Assert.Equal("1", await CountAsync(connection, $"SELECT COUNT(1) FROM sqlite_master WHERE name = '{table}';"));
        }

        Assert.Equal("1", await CountAsync(connection, "SELECT COUNT(1) FROM pragma_table_info('memories') WHERE name = 'embedding';"));
        Assert.Equal("1", await CountAsync(connection, "SELECT COUNT(1) FROM pragma_table_info('sources') WHERE name = 'scope';"));
    }

    [Fact]
    public async Task Estrutura_suporta_busca_lexical_com_sincronização_automatica()
    {
        await using var temporary = new TemporaryDatabase();
        await new SchemaInitializer(temporary.Database).InitializeAsync();

        await using var connection = temporary.Database.OpenConnection();

        var sourceId = Guid.NewGuid().ToString();
        var documentId = Guid.NewGuid().ToString();
        var chunkId = Guid.NewGuid().ToString();

        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText =
                """
                INSERT INTO sources (source_id, root_path, is_authorized, created_at, authorized_at)
                VALUES ($sourceId, $rootPath, 1, $now, $now);

                INSERT INTO documents (document_id, source_id, path, kind, status, content_hash, chunk_count, created_at, updated_at)
                VALUES ($documentId, $sourceId, 'docs/arquitetura.md', 1, 1, 'hash', 1, $now, $now);

                INSERT INTO chunks (chunk_id, document_id, ordinal, text, embedding, created_at, updated_at)
                VALUES ($chunkId, $documentId, 0, 'A arquitetura usa SQLite local com FTS5.', NULL, $now, $now);
                """;

            seed.Parameters.AddWithValue("$sourceId", sourceId);
            seed.Parameters.AddWithValue("$documentId", documentId);
            seed.Parameters.AddWithValue("$chunkId", chunkId);
            seed.Parameters.AddWithValue("$rootPath", Path.GetTempPath());
            seed.Parameters.AddWithValue("$now", Now.ToString("O"));

            await seed.ExecuteNonQueryAsync();
        }

        Assert.Equal("1", await CountAsync(connection, "SELECT COUNT(1) FROM chunks_fts WHERE chunks_fts MATCH 'arquitetura';"));

        await using (var update = connection.CreateCommand())
        {
            update.CommandText = "UPDATE chunks SET text = 'SQLite com FTS5 e WAL.' WHERE chunk_id = $chunkId;";
            update.Parameters.AddWithValue("$chunkId", chunkId);
            await update.ExecuteNonQueryAsync();
        }

        Assert.Equal("0", await CountAsync(connection, "SELECT COUNT(1) FROM chunks_fts WHERE chunks_fts MATCH 'arquitetura';"));
        Assert.Equal("1", await CountAsync(connection, "SELECT COUNT(1) FROM chunks_fts WHERE chunks_fts MATCH 'WAL';"));
    }

    private static async Task<string> CountAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var result = await command.ExecuteScalarAsync();
        return result?.ToString() ?? string.Empty;
    }
}
