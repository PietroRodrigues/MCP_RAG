using System.Data.Common;
using Microsoft.Data.Sqlite;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Persistência de documentos e fragmentos em SQLite. O escopo é sempre resolvido pela fonte de origem,
/// e a substituição de fragmentos ocorre em transação única, mantendo índice lexical e rastreabilidade.
/// </summary>
public sealed class SqliteDocumentStore : IDocumentStore
{
    private const string DocumentColumns = """
        documents.document_id, documents.source_id, documents.path, documents.kind, documents.status,
        documents.content_hash, documents.chunk_count, documents.failure_reason, documents.created_at, documents.updated_at
        """;

    private const string ChunkColumns = "chunk_id, document_id, ordinal, text, embedding, created_at, updated_at";

    private readonly SqliteDatabase _database;

    public SqliteDocumentStore(SqliteDatabase database) => _database = database;

    public async Task<Document?> FindAsync(Guid documentId, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            $"""
             SELECT {DocumentColumns}
             FROM documents
             INNER JOIN sources ON sources.source_id = documents.source_id
             WHERE documents.document_id = $documentId AND sources.scope = $scope
             LIMIT 1;
             """;

        command.Parameters.AddWithValue("$documentId", documentId.ToString());
        command.Parameters.AddWithValue("$scope", scope.Name);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadDocument(reader) : null;
    }

    public async Task<Document?> FindByPathAsync(
        Guid sourceId,
        string relativePath,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            $"""
             SELECT {DocumentColumns}
             FROM documents
             INNER JOIN sources ON sources.source_id = documents.source_id
             WHERE documents.source_id = $sourceId AND documents.path = $path AND sources.scope = $scope
             LIMIT 1;
             """;

        command.Parameters.AddWithValue("$sourceId", sourceId.ToString());
        command.Parameters.AddWithValue("$path", relativePath.Trim());
        command.Parameters.AddWithValue("$scope", scope.Name);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadDocument(reader) : null;
    }

    public async Task<IReadOnlyList<Document>> ListAsync(
        ProjectScope scope,
        DocumentStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var sql = status is null
            ? $"""
               SELECT {DocumentColumns}
               FROM documents
               INNER JOIN sources ON sources.source_id = documents.source_id
               WHERE sources.scope = $scope
               ORDER BY documents.path;
               """
            : $"""
               SELECT {DocumentColumns}
               FROM documents
               INNER JOIN sources ON sources.source_id = documents.source_id
               WHERE sources.scope = $scope AND documents.status = $status
               ORDER BY documents.path;
               """;

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$scope", scope.Name);

        if (status is { } statusFilter)
        {
            command.Parameters.AddWithValue("$status", (int)statusFilter);
        }

        var documents = new List<Document>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            documents.Add(ReadDocument(reader));
        }

        return documents;
    }

    public async Task<IReadOnlyList<Chunk>> GetChunksAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText =
            $"SELECT {ChunkColumns} FROM chunks WHERE document_id = $documentId ORDER BY ordinal;";
        command.Parameters.AddWithValue("$documentId", documentId.ToString());

        var chunks = new List<Chunk>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            chunks.Add(ReadChunk(reader));
        }

        return chunks;
    }

    public Task AddAsync(Document document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO documents
                    (document_id, source_id, path, kind, status, content_hash, chunk_count, failure_reason, created_at, updated_at)
                VALUES
                    ($documentId, $sourceId, $path, $kind, $status, $contentHash, $chunkCount, $failureReason, $createdAt, $updatedAt);
                """;

            AddDocumentParameters(command, document);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                UPDATE documents
                   SET kind = $kind,
                       status = $status,
                       content_hash = $contentHash,
                       chunk_count = $chunkCount,
                       failure_reason = $failureReason,
                       updated_at = $updatedAt
                 WHERE document_id = $documentId;
                """;

            AddDocumentParameters(command, document);
            var affected = await command.ExecuteNonQueryAsync(cancellationToken);

            if (affected == 0)
            {
                throw new DomainRuleException("Documento não encontrado para atualização.");
            }
        }, cancellationToken);
    }

    public Task IndexDocumentAsync(Document document, IReadOnlyList<Chunk> chunks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(chunks);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            var existing = await FindDocumentIdAsync(connection, transaction, document.Id, cancellationToken);

            if (existing)
            {
                await using (var update = connection.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText =
                        """
                        UPDATE documents
                           SET kind = $kind,
                               status = $status,
                               content_hash = $contentHash,
                               chunk_count = $chunkCount,
                               failure_reason = $failureReason,
                               updated_at = $updatedAt
                         WHERE document_id = $documentId;
                        """;

                    AddDocumentParameters(update, document);
                    await update.ExecuteNonQueryAsync(cancellationToken);
                }
            }
            else
            {
                await using (var insert = connection.CreateCommand())
                {
                    insert.Transaction = transaction;
                    insert.CommandText =
                        """
                        INSERT INTO documents
                            (document_id, source_id, path, kind, status, content_hash, chunk_count, failure_reason, created_at, updated_at)
                        VALUES
                            ($documentId, $sourceId, $path, $kind, $status, $contentHash, $chunkCount, $failureReason, $createdAt, $updatedAt);
                        """;

                    AddDocumentParameters(insert, document);
                    await insert.ExecuteNonQueryAsync(cancellationToken);
                }
            }

            await using (var remove = connection.CreateCommand())
            {
                remove.Transaction = transaction;
                remove.CommandText = "DELETE FROM chunks WHERE document_id = $documentId;";
                remove.Parameters.AddWithValue("$documentId", document.Id.ToString());
                await remove.ExecuteNonQueryAsync(cancellationToken);
            }

            foreach (var chunk in chunks)
            {
                await using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText =
                    """
                    INSERT INTO chunks (chunk_id, document_id, ordinal, text, embedding, created_at, updated_at)
                    VALUES ($chunkId, $documentId, $ordinal, $text, $embedding, $createdAt, $updatedAt);
                    """;

                insert.Parameters.AddWithValue("$chunkId", chunk.Id.ToString());
                insert.Parameters.AddWithValue("$documentId", document.Id.ToString());
                insert.Parameters.AddWithValue("$ordinal", chunk.Ordinal);
                insert.Parameters.AddWithValue("$text", chunk.Text);
                insert.Parameters.AddWithValue("$embedding", EmbeddingBlob.ToParameter(chunk.Embedding));
                insert.Parameters.AddWithValue("$createdAt", chunk.CreatedAt.ToString("O"));
                insert.Parameters.AddWithValue("$updatedAt", chunk.UpdatedAt.ToString("O"));

                await insert.ExecuteNonQueryAsync(cancellationToken);
            }
        }, cancellationToken);
    }

    private static async Task<bool> FindDocumentIdAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(1) FROM documents WHERE document_id = $documentId;";
        command.Parameters.AddWithValue("$documentId", documentId.ToString());

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result) > 0;
    }

    private static void AddDocumentParameters(SqliteCommand command, Document document)
    {
        command.Parameters.AddWithValue("$documentId", document.Id.ToString());
        command.Parameters.AddWithValue("$sourceId", document.SourceId.ToString());
        command.Parameters.AddWithValue("$path", document.Path);
        command.Parameters.AddWithValue("$kind", (int)document.Kind);
        command.Parameters.AddWithValue("$status", (int)document.Status);
        command.Parameters.AddWithValue("$contentHash", document.ContentHash);
        command.Parameters.AddWithValue("$chunkCount", document.ChunkCount);
        command.Parameters.AddWithValue("$failureReason", (object?)document.FailureReason ?? DBNull.Value);
        command.Parameters.AddWithValue("$createdAt", document.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", document.UpdatedAt.ToString("O"));
    }

    private static Document ReadDocument(DbDataReader reader) => Document.Restore(
        Guid.Parse(reader.GetString(0)),
        Guid.Parse(reader.GetString(1)),
        reader.GetString(2),
        (DocumentKind)reader.GetInt32(3),
        (DocumentStatus)reader.GetInt32(4),
        reader.GetString(5),
        reader.GetInt32(6),
        reader.IsDBNull(7) ? null : reader.GetString(7),
        ParseTimestamp(reader.GetString(8)),
        ParseTimestamp(reader.GetString(9)));

    private static Chunk ReadChunk(DbDataReader reader)
    {
        var embedding = reader.IsDBNull(4) ? ReadOnlyMemory<float>.Empty : EmbeddingBlob.FromBlob((byte[])reader.GetValue(4));

        return Chunk.Restore(
            Guid.Parse(reader.GetString(0)),
            Guid.Parse(reader.GetString(1)),
            reader.GetInt32(2),
            reader.GetString(3),
            embedding,
            ParseTimestamp(reader.GetString(5)),
            ParseTimestamp(reader.GetString(6)));
    }

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.RoundtripKind);
}
