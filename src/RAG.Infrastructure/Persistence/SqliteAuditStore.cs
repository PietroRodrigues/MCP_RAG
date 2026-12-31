using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;

namespace RAG.Infrastructure.Persistence;

/// <summary>Consulta do log de auditoria em SQLite, sempre filtrada por escopo.</summary>
public sealed class SqliteAuditStore : IAuditStore
{
    private const int DefaultMaxResults = 50;
    private const int MaxResultsCeiling = 500;

    private readonly SqliteDatabase _database;

    public SqliteAuditStore(SqliteDatabase database) => _database = database;

    public async Task<IReadOnlyList<AuditEntry>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var sql = new System.Text.StringBuilder(
            """
            SELECT occurred_at, actor, action, scope, entity_id, outcome, detail
            FROM audit_log
            WHERE scope = $scope
            """);

        if (query.Actor is not null)
        {
            sql.Append(" AND actor = $actor");
        }

        if (query.Action is not null)
        {
            sql.Append(" AND action = $action");
        }

        if (query.Outcome is not null)
        {
            sql.Append(" AND outcome = $outcome");
        }

        sql.Append(" ORDER BY id DESC LIMIT $limit;");

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql.ToString();
        command.Parameters.AddWithValue("$scope", query.Scope.Name);

        if (query.Actor is not null)
        {
            command.Parameters.AddWithValue("$actor", query.Actor);
        }

        if (query.Action is { } action)
        {
            command.Parameters.AddWithValue("$action", (int)action);
        }

        if (query.Outcome is { } outcome)
        {
            command.Parameters.AddWithValue("$outcome", (int)outcome);
        }

        var limit = query.MaxResults <= 0 ? DefaultMaxResults : Math.Min(query.MaxResults, MaxResultsCeiling);
        command.Parameters.AddWithValue("$limit", limit);

        var entries = new List<AuditEntry>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new AuditEntry(
                DateTimeOffset.Parse(reader.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind),
                reader.GetString(1),
                (AuditAction)reader.GetInt32(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                (AuditOutcome)reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return entries;
    }
}
