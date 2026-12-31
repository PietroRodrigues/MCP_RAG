using RAG.Domain.Contracts;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Leases de ingestão em SQLite. A aquisição é atômica por <c>INSERT ... ON CONFLICT</c> com
/// condição de expiração, evitando processamento duplicado entre execuções concorrentes.
/// </summary>
public sealed class SqliteIngestionLockStore : IIngestionLockStore
{
    private readonly SqliteDatabase _database;
    private readonly IClock _clock;

    public SqliteIngestionLockStore(SqliteDatabase database, IClock clock)
    {
        _database = database;
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<bool> TryAcquireAsync(string lockKey, string ownerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Duração do lease deve ser positiva.");
        }

        var now = _clock.UtcNow;

        return await _database.ExecuteInTransactionAsync<int>(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO ingestion_locks (lock_key, owner_id, acquired_at, expires_at)
                VALUES ($lockKey, $ownerId, $acquiredAt, $expiresAt)
                ON CONFLICT(lock_key) DO UPDATE SET
                    owner_id = excluded.owner_id,
                    acquired_at = excluded.acquired_at,
                    expires_at = excluded.expires_at
                WHERE ingestion_locks.expires_at < $now;
                """;

            command.Parameters.AddWithValue("$lockKey", lockKey);
            command.Parameters.AddWithValue("$ownerId", ownerId);
            command.Parameters.AddWithValue("$acquiredAt", now.ToString("O"));
            command.Parameters.AddWithValue("$expiresAt", now.Add(leaseDuration).ToString("O"));
            command.Parameters.AddWithValue("$now", now.ToString("O"));

            return await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken) > 0;
    }

    public Task ReleaseAsync(string lockKey, string ownerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM ingestion_locks WHERE lock_key = $lockKey AND owner_id = $ownerId;";
            command.Parameters.AddWithValue("$lockKey", lockKey);
            command.Parameters.AddWithValue("$ownerId", ownerId);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }
}
