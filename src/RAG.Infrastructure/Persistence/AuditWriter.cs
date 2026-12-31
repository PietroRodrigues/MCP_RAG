using Microsoft.Data.Sqlite;
using RAG.Domain.Entities;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Gravação de auditoria dentro da transação da operação auditada, garantindo atomicidade
/// entre a alteração de dados e o registro correspondente (seção 11 do ArquiteturaBase).
/// </summary>
internal static class AuditWriter
{
    public static async Task WriteAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        AuditEntry entry,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(entry);

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO audit_log (occurred_at, actor, action, scope, entity_id, outcome, detail)
            VALUES ($occurredAt, $actor, $action, $scope, $entityId, $outcome, $detail);
            """;

        command.Parameters.AddWithValue("$occurredAt", entry.OccurredAt.ToString("O"));
        command.Parameters.AddWithValue("$actor", entry.Actor);
        command.Parameters.AddWithValue("$action", (int)entry.Action);
        command.Parameters.AddWithValue("$scope", entry.Scope);
        command.Parameters.AddWithValue("$entityId", (object?)entry.EntityId ?? DBNull.Value);
        command.Parameters.AddWithValue("$outcome", (int)entry.Outcome);
        command.Parameters.AddWithValue("$detail", (object?)entry.Detail ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
