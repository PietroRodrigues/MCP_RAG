using System.Data.Common;
using Microsoft.Data.Sqlite;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Infrastructure.Persistence;

/// <summary>Persistência de fontes locais em SQLite, com filtro de escopo em todas as leituras.</summary>
public sealed class SqliteSourceStore : ISourceStore
{
    private const string Columns = "source_id, root_path, scope, is_authorized, created_at, authorized_at";

    private readonly SqliteDatabase _database;

    public SqliteSourceStore(SqliteDatabase database) => _database = database;

    public async Task<Source?> FindAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = $"SELECT {Columns} FROM sources WHERE source_id = $sourceId AND scope = $scope LIMIT 1;";
        command.Parameters.AddWithValue("$sourceId", id.ToString());
        command.Parameters.AddWithValue("$scope", scope.Name);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadSource(reader) : null;
    }

    public async Task<IReadOnlyList<Source>> ListAsync(
        ProjectScope scope,
        bool onlyAuthorized = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var sql = onlyAuthorized
            ? $"SELECT {Columns} FROM sources WHERE scope = $scope AND is_authorized = 1 ORDER BY root_path;"
            : $"SELECT {Columns} FROM sources WHERE scope = $scope ORDER BY root_path;";

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = sql;
        command.Parameters.AddWithValue("$scope", scope.Name);

        var sources = new List<Source>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            sources.Add(ReadSource(reader));
        }

        return sources;
    }

    public async Task<IReadOnlyList<ProjectScope>> ListScopesAsync(CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT DISTINCT scope FROM sources WHERE is_authorized = 1 ORDER BY scope;";

        await using var connection = await _database.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var scopes = new List<ProjectScope>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            scopes.Add(ProjectScope.Create(reader.GetString(0)));
        }

        return scopes;
    }

    public Task AddAsync(Source source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO sources (source_id, root_path, scope, is_authorized, created_at, authorized_at)
                VALUES ($sourceId, $rootPath, $scope, $isAuthorized, $createdAt, $authorizedAt);
                """;

            AddParameters(command, source);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task UpdateAsync(Source source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            var previouslyAuthorized = await FindAuthorizationAsync(connection, transaction, source.Id, cancellationToken);

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                UPDATE sources
                   SET root_path = $rootPath,
                       scope = $scope,
                       is_authorized = $isAuthorized,
                       authorized_at = $authorizedAt
                 WHERE source_id = $sourceId;
                """;

            AddParameters(command, source);
            await command.ExecuteNonQueryAsync(cancellationToken);

            if (previouslyAuthorized is null || previouslyAuthorized.Value == source.IsAuthorized)
            {
                return;
            }

            // Mudança de autorização é operação sensível: fica registrada em auditoria.
            await AuditWriter.WriteAsync(
                connection,
                transaction,
                new AuditEntry(
                    source.AuthorizedAt ?? source.CreatedAt,
                    "sistema",
                    source.IsAuthorized ? AuditAction.SourceAuthorize : AuditAction.SourceRevoke,
                    source.Scope.Name,
                    source.Id.ToString(),
                    AuditOutcome.Success,
                    source.RootPath),
                cancellationToken);
        }, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await _database.ExecuteTransactionAsync(async (connection, transaction) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                DELETE FROM sources
                 WHERE source_id = $sourceId AND scope = $scope;
                """;

            command.Parameters.AddWithValue("$sourceId", id.ToString());
            command.Parameters.AddWithValue("$scope", scope.Name);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }, cancellationToken);
    }

    private static async Task<bool?> FindAuthorizationAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid sourceId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT is_authorized FROM sources WHERE source_id = $sourceId LIMIT 1;";
        command.Parameters.AddWithValue("$sourceId", sourceId.ToString());

        var result = await command.ExecuteScalarAsync(cancellationToken);

        return result is null ? null : Convert.ToInt32(result) != 0;
    }

    private static void AddParameters(SqliteCommand command, Source source)
    {
        command.Parameters.AddWithValue("$sourceId", source.Id.ToString());
        command.Parameters.AddWithValue("$rootPath", source.RootPath);
        command.Parameters.AddWithValue("$scope", source.Scope.Name);
        command.Parameters.AddWithValue("$isAuthorized", source.IsAuthorized ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", source.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$authorizedAt", (object?)source.AuthorizedAt?.ToString("O") ?? DBNull.Value);
    }

    private static Source ReadSource(DbDataReader reader) => Source.Restore(
        Guid.Parse(reader.GetString(0)),
        reader.GetString(1),
        ProjectScope.Create(reader.GetString(2)),
        reader.GetInt32(3) != 0,
        DateTimeOffset.Parse(reader.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind),
        reader.IsDBNull(5)
            ? null
            : DateTimeOffset.Parse(reader.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind));
}
