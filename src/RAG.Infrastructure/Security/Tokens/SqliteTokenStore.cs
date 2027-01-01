using System.Text.Json;
using Microsoft.Data.Sqlite;
using RAG.Infrastructure.Security.Tokens.Models;
using RAG.Infrastructure.Persistence;

namespace RAG.Infrastructure.Security.Tokens;

/// <summary>
/// Implementação SQLite do ITokenStore.
/// </summary>
public sealed class SqliteTokenStore : ITokenStore
{
    private readonly SqliteDatabase _database;

    public SqliteTokenStore(SqliteDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    public async Task<HarnessCredential> CreateAsync(HarnessCredential credential, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);
        const string sql = """
            INSERT INTO harness_credentials (
                id, identity, token_hash, salt, scopes, permissions,
                created_at, expires_at, last_used_at, is_revoked, revocation_reason, metadata
            ) VALUES (
                $id, $identity, $tokenHash, $salt, $scopes, $permissions,
                $createdAt, $expiresAt, $lastUsedAt, $isRevoked, $revocationReason, $metadata
            );
            """;

        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            AddParameters(command, credential);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);

        return credential;
    }

    public Task<HarnessCredential?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => QuerySingleAsync("SELECT * FROM harness_credentials WHERE id = $id LIMIT 1;",
            cmd => cmd.Parameters.AddWithValue("$id", id.ToString()), cancellationToken);

    public Task<HarnessCredential?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        return QuerySingleAsync("SELECT * FROM harness_credentials WHERE token_hash = $tokenHash LIMIT 1;",
            cmd => cmd.Parameters.AddWithValue("$tokenHash", tokenHash), cancellationToken);
    }

    public Task<HarnessCredential?> GetByIdentityAsync(string identity, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        return QuerySingleAsync("SELECT * FROM harness_credentials WHERE identity = $identity LIMIT 1;",
            cmd => cmd.Parameters.AddWithValue("$identity", identity), cancellationToken);
    }

    public Task<IReadOnlyList<HarnessCredential>> ListAsync(CancellationToken cancellationToken = default)
        => QueryListAsync("SELECT * FROM harness_credentials ORDER BY created_at DESC;", _ => { }, cancellationToken);

    public Task<IReadOnlyList<HarnessCredential>> ListActiveAsync(CancellationToken cancellationToken = default)
        => QueryListAsync(
            """
            SELECT * FROM harness_credentials
            WHERE is_revoked = 0
              AND (expires_at IS NULL OR expires_at > $now)
            ORDER BY created_at DESC;
            """,
            cmd => cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O")),
            cancellationToken);

    public async Task UpdateAsync(HarnessCredential credential, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);
        const string sql = """
            UPDATE harness_credentials SET
                identity = $identity,
                scopes = $scopes,
                permissions = $permissions,
                expires_at = $expiresAt,
                last_used_at = $lastUsedAt,
                is_revoked = $isRevoked,
                revocation_reason = $revocationReason,
                metadata = $metadata
            WHERE id = $id;
            """;

        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            AddParameters(command, credential);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task RevokeAsync(Guid id, string reason, CancellationToken cancellationToken = default)
    {
        const string sql = "UPDATE harness_credentials SET is_revoked = 1, revocation_reason = $reason WHERE id = $id;";
        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$reason", reason ?? string.Empty);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        const string sql = "DELETE FROM harness_credentials WHERE id = $id;";
        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", id.ToString());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task RecordUsageAsync(Guid id, CancellationToken cancellationToken = default)
    {
        const string sql = "UPDATE harness_credentials SET last_used_at = $now WHERE id = $id;";
        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    private static void AddParameters(SqliteCommand command, HarnessCredential credential)
    {
        command.Parameters.AddWithValue("$id", credential.Id.ToString());
        command.Parameters.AddWithValue("$identity", credential.Identity);
        command.Parameters.AddWithValue("$tokenHash", credential.TokenHash);
        command.Parameters.AddWithValue("$salt", credential.Salt);
        command.Parameters.AddWithValue("$scopes", JsonSerializer.Serialize(credential.Scopes));
        command.Parameters.AddWithValue("$permissions", JsonSerializer.Serialize(credential.Permissions));
        command.Parameters.AddWithValue("$createdAt", credential.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$expiresAt", credential.ExpiresAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$lastUsedAt", credential.LastUsedAt?.ToString("O") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$isRevoked", credential.IsRevoked ? 1 : 0);
        command.Parameters.AddWithValue("$revocationReason", credential.RevocationReason ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$metadata", JsonSerializer.Serialize(credential.Metadata));
    }

    private async Task<HarnessCredential?> QuerySingleAsync(string sql, Action<SqliteCommand> addParams, CancellationToken cancellationToken)
    {
        HarnessCredential? result = null;
        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            addParams(command);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
                result = MapCredential(reader);
        }, cancellationToken);
        return result;
    }

    private async Task<IReadOnlyList<HarnessCredential>> QueryListAsync(string sql, Action<SqliteCommand> addParams, CancellationToken cancellationToken)
    {
        var list = new List<HarnessCredential>();
        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            addParams(command);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                list.Add(MapCredential(reader));
        }, cancellationToken);
        return list;
    }

    private static HarnessCredential MapCredential(SqliteDataReader reader)
    {
        return new HarnessCredential
        {
            Id = Guid.Parse(reader.GetString(0)),
            Identity = reader.GetString(1),
            TokenHash = reader.GetString(2),
            Salt = reader.GetString(3),
            Scopes = JsonSerializer.Deserialize<List<string>>(reader.GetString(4)) ?? new(),
            Permissions = JsonSerializer.Deserialize<List<string>>(reader.GetString(5)) ?? new(),
            CreatedAt = DateTimeOffset.Parse(reader.GetString(6)),
            ExpiresAt = reader.IsDBNull(7) ? null : DateTimeOffset.Parse(reader.GetString(7)),
            LastUsedAt = reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8)),
            IsRevoked = reader.GetInt32(9) == 1,
            RevocationReason = reader.IsDBNull(10) ? null : reader.GetString(10),
            Metadata = JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString(11)) ?? new(StringComparer.OrdinalIgnoreCase)
        };
    }
}

