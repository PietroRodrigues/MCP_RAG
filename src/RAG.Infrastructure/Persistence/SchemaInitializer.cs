using System.Reflection;
using Microsoft.Data.Sqlite;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Aplica migrações SQL versionadas, de forma idempotente, registrando cada versão aplicada
/// em <c>schema_migrations</c>. Novas migrações entram na array <see cref="Migrations"/>.
/// </summary>
public sealed class SchemaInitializer
{
    private const string ResourcePrefix = "RAG.Infrastructure.Persistence.Schema.";

    private static readonly (int Version, string FileName)[] Migrations =
    [
        (1, "V001__initial.sql"),
        (2, "V002__escopo_em_fontes.sql"),
        (3, "V003__embedding_e_fts_memorias.sql"),
        (4, "V004__memory_links.sql"),
        (5, "V005__audit_log.sql"),
    ];

    private readonly SqliteDatabase _database;

    public SchemaInitializer(SqliteDatabase database)
    {
        _database = database;
    }

    /// <summary>Aplica as migrações ainda não registradas.</summary>
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _database.ExecuteInTransactionAsync<int>(async (connection, transaction) =>
        {
            await EnsureMigrationsTableAsync(connection, transaction, cancellationToken);

            var applied = await GetAppliedVersionsAsync(connection, transaction, cancellationToken);

            foreach (var (version, fileName) in Migrations)
            {
                if (applied.Contains(version))
                {
                    continue;
                }

                await ApplyMigrationAsync(connection, transaction, version, fileName, cancellationToken);
            }

            return 0;
        }, cancellationToken);

    private static async Task EnsureMigrationsTableAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version     INTEGER PRIMARY KEY,
                applied_at  TEXT NOT NULL
            );
            """;

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<HashSet<int>> GetAppliedVersionsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        const string sql = "SELECT version FROM schema_migrations;";

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        var versions = new HashSet<int>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(reader.GetInt32(0));
        }

        return versions;
    }

    private static async Task ApplyMigrationAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        int version,
        string fileName,
        CancellationToken cancellationToken)
    {
        var script = LoadScript(fileName);

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = script;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO schema_migrations (version, applied_at) VALUES ($version, $appliedAt);";
            command.Parameters.AddWithValue("$version", version);
            command.Parameters.AddWithValue("$appliedAt", DateTimeOffset.UtcNow.ToString("O"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static string LoadScript(string fileName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = ResourcePrefix + fileName;

        using var stream = assembly.GetManifestResourceStream(resourceName)
                           ?? throw new InvalidOperationException($"Recurso de migração não encontrado: {resourceName}.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
