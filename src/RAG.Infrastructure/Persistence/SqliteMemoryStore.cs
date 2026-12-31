using System.Data.Common;
using System.Text;
using Microsoft.Data.Sqlite;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Persistência de memórias em SQLite. Toda escrita grava o histórico em <c>memory_versions</c>
/// na mesma transação e toda leitura aplica o filtro de escopo (seções 5, 9 e 11 do ArquiteturaBase).
/// </summary>
public sealed class SqliteMemoryStore : IMemoryStore
{
    private const string Columns = """
        memory_id, category, content, scope, confidence, importance, status, provenance,
        supersedes_id, version, created_at, updated_at
        """;

    private readonly SqliteDatabase _database;
    private readonly IClock _clock;
    private readonly IEmbeddingProvider _embeddingProvider;

    public SqliteMemoryStore(SqliteDatabase database, IClock clock, IEmbeddingProvider embeddingProvider)
    {
        _database = database;
        _clock = clock;
        _embeddingProvider = embeddingProvider ?? throw new ArgumentNullException(nameof(embeddingProvider));
    }

    public async Task<Memory?> FindAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = $"SELECT {Columns} FROM memories WHERE memory_id = $memoryId AND scope = $scope LIMIT 1;";
        command.Parameters.AddWithValue("$memoryId", id.ToString());
        command.Parameters.AddWithValue("$scope", scope.Name);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadMemory(reader) : null;
    }

    public async Task<IReadOnlyList<Memory>> QueryAsync(MemoryQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var sql = new StringBuilder($"SELECT {Columns} FROM memories WHERE scope = $scope");

        if (query.Category is { } category)
        {
            sql.Append(" AND category = $category");
        }

        if (query.Status is { } status)
        {
            sql.Append(" AND status = $status");
        }
        else
        {
            // Descartadas só aparecem quando solicitadas explicitamente.
            sql.Append(" AND status <> $discarded");
        }

        if (query.MinConfidence > 0d)
        {
            sql.Append(" AND confidence >= $minConfidence");
        }

        sql.Append(" ORDER BY updated_at DESC LIMIT $maxResults;");

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql.ToString();
        command.Parameters.AddWithValue("$scope", query.Scope.Name);

        if (query.Category is { } categoryFilter)
        {
            command.Parameters.AddWithValue("$category", (int)categoryFilter);
        }

        if (query.Status is { } statusFilter)
        {
            command.Parameters.AddWithValue("$status", (int)statusFilter);
        }
        else
        {
            command.Parameters.AddWithValue("$discarded", (int)MemoryStatus.Discarded);
        }

        if (query.MinConfidence > 0d)
        {
            command.Parameters.AddWithValue("$minConfidence", query.MinConfidence);
        }

        command.Parameters.AddWithValue("$maxResults", Math.Max(1, query.MaxResults));

        var memories = new List<Memory>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            memories.Add(ReadMemory(reader));
        }

        return memories;
    }

    public Task AddAsync(Memory memory, string actor, string? reason = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using (var insert = connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText =
                    """
                    INSERT INTO memories
                        (memory_id, category, content, scope, confidence, importance, status, provenance,
                         supersedes_id, version, created_at, updated_at, embedding)
                    VALUES
                        ($memoryId, $category, $content, $scope, $confidence, $importance, $status, $provenance,
                         $supersedesId, $version, $createdAt, $updatedAt, $embedding);
                    """;

                AddMemoryParameters(insert, memory);
                insert.Parameters.AddWithValue("$embedding", await EmbedAsync(memory.Content, cancellationToken));
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await InsertVersionAsync(connection, transaction, memory, actor, reason, _clock.UtcNow, cancellationToken);

            await AuditWriter.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    _clock.UtcNow,
                    actor,
                    AuditAction.MemorySave,
                    memory.Scope.Name,
                    memory.Id.ToString(),
                    AuditOutcome.Success,
                    reason),
                cancellationToken);
        }, cancellationToken);
    }

    public Task UpdateAsync(Memory memory, string actor, string? reason = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText =
                    """
                    UPDATE memories
                       SET content = $content,
                           confidence = $confidence,
                           importance = $importance,
                           status = $status,
                           supersedes_id = $supersedesId,
                           version = $version,
                           updated_at = $updatedAt,
                           embedding = $embedding
                     WHERE memory_id = $memoryId
                       AND scope = $scope;
                    """;

                AddMemoryParameters(update, memory);
                update.Parameters.AddWithValue("$embedding", await EmbedAsync(memory.Content, cancellationToken));
                var affected = await update.ExecuteNonQueryAsync(cancellationToken);

                if (affected == 0)
                {
                    throw new DomainRuleException("Memória não encontrada no escopo informado.");
                }
            }

            await InsertVersionAsync(connection, transaction, memory, actor, reason, _clock.UtcNow, cancellationToken);

            await AuditWriter.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    _clock.UtcNow,
                    actor,
                    AuditAction.MemoryUpdate,
                    memory.Scope.Name,
                    memory.Id.ToString(),
                    AuditOutcome.Success,
                    reason),
                cancellationToken);
        }, cancellationToken);
    }

    public Task RemoveAsync(
        Guid id,
        ProjectScope scope,
        string actor,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            Memory? current = null;

            await using (var select = connection.CreateCommand())
            {
                select.Transaction = transaction;
                select.CommandText = $"SELECT {Columns} FROM memories WHERE memory_id = $memoryId AND scope = $scope LIMIT 1;";
                select.Parameters.AddWithValue("$memoryId", id.ToString());
                select.Parameters.AddWithValue("$scope", scope.Name);

                await using var reader = await select.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                {
                    current = ReadMemory(reader);
                }
            }

            if (current is null)
            {
                return;
            }

            if (current.Status == MemoryStatus.Discarded)
            {
                // Exclusão já aplicada: operação idempotente.
                return;
            }

            if (!current.CanTransitionTo(MemoryStatus.Discarded))
            {
                throw new DomainRuleException($"Memória em estado {current.Status} não pode ser descartada.");
            }

            var discarded = current.TransitionTo(MemoryStatus.Discarded, _clock.UtcNow);

            await using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = "UPDATE memories SET status = $status, updated_at = $updatedAt WHERE memory_id = $memoryId AND scope = $scope;";
                update.Parameters.AddWithValue("$status", (int)MemoryStatus.Discarded);
                update.Parameters.AddWithValue("$updatedAt", discarded.UpdatedAt.ToString("O"));
                update.Parameters.AddWithValue("$memoryId", id.ToString());
                update.Parameters.AddWithValue("$scope", scope.Name);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }

            await InsertVersionAsync(connection, transaction, discarded, actor, reason ?? "exclusão solicitada", _clock.UtcNow, cancellationToken);

            await AuditWriter.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    _clock.UtcNow,
                    actor,
                    AuditAction.MemoryForget,
                    scope.Name,
                    id.ToString(),
                    AuditOutcome.Success,
                    reason ?? "exclusão solicitada"),
                cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<MemoryVersion>> GetVersionsAsync(Guid memoryId, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT memory_id, version, content, status, confidence, reason, actor, recorded_at
            FROM memory_versions
            WHERE memory_id = $memoryId
            ORDER BY version;
            """;

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$memoryId", memoryId.ToString());

        var versions = new List<MemoryVersion>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(new MemoryVersion(
                Guid.Parse(reader.GetString(0)),
                reader.GetInt32(1),
                reader.GetString(2),
                (MemoryStatus)reader.GetInt32(3),
                reader.GetDouble(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetString(6),
                DateTimeOffset.Parse(reader.GetString(7), null, System.Globalization.DateTimeStyles.RoundtripKind)));
        }

        return versions;
    }

    public Task AddLinkAsync(
        Guid memoryId,
        Guid relatedMemoryId,
        MemoryLinkKind kind,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (memoryId == relatedMemoryId)
        {
            throw new DomainRuleException("Uma memória não pode vincular-se a si mesma.");
        }

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            var exists = await CountMemoriesInScopeAsync(connection, transaction, memoryId, relatedMemoryId, scope, cancellationToken);

            if (exists != 2)
            {
                throw new DomainRuleException("Vínculo exige duas memórias existentes no escopo informado.");
            }

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO memory_links (memory_id, related_memory_id, link_kind, created_at)
                SELECT $memoryId, $relatedMemoryId, $kind, $createdAt
                WHERE NOT EXISTS (
                    SELECT 1 FROM memory_links
                    WHERE memory_id = $memoryId AND related_memory_id = $relatedMemoryId AND link_kind = $kind
                );
                """;

            command.Parameters.AddWithValue("$memoryId", memoryId.ToString());
            command.Parameters.AddWithValue("$relatedMemoryId", relatedMemoryId.ToString());
            command.Parameters.AddWithValue("$kind", (int)kind);
            command.Parameters.AddWithValue("$createdAt", _clock.UtcNow.ToString("O"));

            await command.ExecuteNonQueryAsync(cancellationToken);

            await AuditWriter.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    _clock.UtcNow,
                    "sistema",
                    AuditAction.MemoryLink,
                    scope.Name,
                    memoryId.ToString(),
                    AuditOutcome.Success,
                    $"{kind} -> {relatedMemoryId}"),
                cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<MemoryLink>> GetLinksAsync(Guid memoryId, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        const string sql = """
            SELECT l.memory_id, l.related_memory_id, l.link_kind, l.created_at
            FROM memory_links l
            INNER JOIN memories m ON m.memory_id = l.memory_id
            WHERE l.memory_id = $memoryId AND m.scope = $scope
            ORDER BY l.created_at;
            """;

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$memoryId", memoryId.ToString());
        command.Parameters.AddWithValue("$scope", scope.Name);

        var links = new List<MemoryLink>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            links.Add(new MemoryLink(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                (MemoryLinkKind)reader.GetInt32(2),
                ParseTimestamp(reader.GetString(3))));
        }

        return links;
    }

    private static async Task<int> CountMemoriesInScopeAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid memoryId,
        Guid relatedMemoryId,
        ProjectScope scope,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(1) FROM memories WHERE scope = $scope AND memory_id IN ($memoryId, $relatedMemoryId);";
        command.Parameters.AddWithValue("$scope", scope.Name);
        command.Parameters.AddWithValue("$memoryId", memoryId.ToString());
        command.Parameters.AddWithValue("$relatedMemoryId", relatedMemoryId.ToString());

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    private async Task<object> EmbedAsync(string content, CancellationToken cancellationToken)
    {
        var embedding = await _embeddingProvider.EmbedAsync(content, cancellationToken);

        if (embedding.IsEmpty)
        {
            throw new DomainRuleException("Provedor de embeddings retornou vetor vazio.");
        }

        return EmbeddingBlob.ToParameter(embedding);
    }

    private static void AddMemoryParameters(SqliteCommand command, Memory memory)
    {
        command.Parameters.AddWithValue("$memoryId", memory.Id.ToString());
        command.Parameters.AddWithValue("$category", (int)memory.Category);
        command.Parameters.AddWithValue("$content", memory.Content);
        command.Parameters.AddWithValue("$scope", memory.Scope.Name);
        command.Parameters.AddWithValue("$confidence", memory.Confidence);
        command.Parameters.AddWithValue("$importance", memory.Importance);
        command.Parameters.AddWithValue("$status", (int)memory.Status);
        command.Parameters.AddWithValue("$provenance", (int)memory.Provenance);
        command.Parameters.AddWithValue("$supersedesId", (object?)memory.SupersedesId?.ToString() ?? DBNull.Value);
        command.Parameters.AddWithValue("$version", memory.Version);
        command.Parameters.AddWithValue("$createdAt", memory.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", memory.UpdatedAt.ToString("O"));
    }

    private static async Task InsertVersionAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Memory memory,
        string actor,
        string? reason,
        DateTimeOffset recordedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO memory_versions (memory_id, version, content, status, confidence, reason, actor, recorded_at)
            VALUES ($memoryId, $version, $content, $status, $confidence, $reason, $actor, $recordedAt);
            """;

        command.Parameters.AddWithValue("$memoryId", memory.Id.ToString());
        command.Parameters.AddWithValue("$version", memory.Version);
        command.Parameters.AddWithValue("$content", memory.Content);
        command.Parameters.AddWithValue("$status", (int)memory.Status);
        command.Parameters.AddWithValue("$confidence", memory.Confidence);
        command.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
        command.Parameters.AddWithValue("$actor", actor);
        command.Parameters.AddWithValue("$recordedAt", recordedAt.ToString("O"));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Ordem das colunas: memory_id, category, content, scope, confidence, importance,
    // status, provenance, supersedes_id, version, created_at, updated_at.
    private static Memory ReadMemory(DbDataReader reader) => Memory.Restore(
        Guid.Parse(reader.GetString(0)),
        (MemoryCategory)reader.GetInt32(1),
        reader.GetString(2),
        ProjectScope.Create(reader.GetString(3)),
        reader.GetDouble(4),
        reader.GetDouble(5),
        (MemoryStatus)reader.GetInt32(6),
        (Provenance)reader.GetInt32(7),
        ParseTimestamp(reader.GetString(10)),
        ParseTimestamp(reader.GetString(11)),
        reader.IsDBNull(8) ? null : Guid.Parse(reader.GetString(8)),
        reader.GetInt32(9));

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.RoundtripKind);
}
