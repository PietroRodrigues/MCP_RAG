using RAG.Domain.Contracts;
using RAG.Domain.Entities;

namespace RAG.Infrastructure.Persistence;

/// <summary>Persistência do estado de varredura das fontes em SQLite.</summary>
public sealed class SqliteIngestionStateStore : IIngestionStateStore
{
    private readonly SqliteDatabase _database;

    public SqliteIngestionStateStore(SqliteDatabase database) => _database = database;

    public async Task<IngestionState?> FindAsync(Guid sourceId, CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT source_id, last_scan_at, last_error, updated_at FROM ingestion_state WHERE source_id = $sourceId LIMIT 1;";

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$sourceId", sourceId.ToString());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        return await reader.ReadAsync(cancellationToken)
            ? new IngestionState(
                Guid.Parse(reader.GetString(0)),
                reader.IsDBNull(1) ? null : ParseTimestamp(reader.GetString(1)),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                ParseTimestamp(reader.GetString(3)))
            : null;
    }

    public Task SaveAsync(IngestionState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO ingestion_state (source_id, last_scan_at, last_error, updated_at)
                VALUES ($sourceId, $lastScanAt, $lastError, $updatedAt)
                ON CONFLICT(source_id) DO UPDATE SET
                    last_scan_at = excluded.last_scan_at,
                    last_error = excluded.last_error,
                    updated_at = excluded.updated_at;
                """;

            command.Parameters.AddWithValue("$sourceId", state.SourceId.ToString());
            command.Parameters.AddWithValue("$lastScanAt", (object?)state.LastScanAt?.ToString("O") ?? DBNull.Value);
            command.Parameters.AddWithValue("$lastError", (object?)state.LastError ?? DBNull.Value);
            command.Parameters.AddWithValue("$updatedAt", state.UpdatedAt.ToString("O"));

            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.RoundtripKind);
}
