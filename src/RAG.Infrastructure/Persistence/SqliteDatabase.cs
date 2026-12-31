using Microsoft.Data.Sqlite;

namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Acesso ao SQLite local em modo WAL, com tempo de espera para escritas concorrentes
/// e transações explícitas (ADR-0002 e seção 9 do ArquiteturaBase).
/// </summary>
public sealed class SqliteDatabase
{
    private readonly string _connectionString;

    public SqliteDatabase(string databasePath, int busyTimeoutMilliseconds = 5_000)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        if (busyTimeoutMilliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(busyTimeoutMilliseconds), "Tempo de espera não pode ser negativo.");
        }

        DatabasePath = Path.GetFullPath(databasePath);
        BusyTimeoutMilliseconds = busyTimeoutMilliseconds;

        var directory = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder { DataSource = DatabasePath }.ToString();
    }

    /// <summary>Caminho absoluto do arquivo do banco.</summary>
    public string DatabasePath { get; }

    public int BusyTimeoutMilliseconds { get; }

    /// <summary>Abre uma conexão configurada (WAL, busy_timeout e foreign_keys).</summary>
    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        Configure(connection);
        return connection;
    }

    public async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        Configure(connection);
        return connection;
    }

    /// <summary>
    /// Executa uma unidade de trabalho em transação, com rollback em caso de falha.
    /// A transação é criada uma única vez e repassada à ação, evitando transações aninhadas.
    /// </summary>
    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<SqliteConnection, SqliteTransaction, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var connection = await OpenConnectionAsync(cancellationToken);

        await using (connection)
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

            try
            {
                var result = await action(connection, transaction);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
    }

    /// <summary>Executa uma unidade de trabalho sem resultado em transação, com rollback em caso de falha.</summary>
    public Task ExecuteTransactionAsync(
        Func<SqliteConnection, SqliteTransaction, Task> action,
        CancellationToken cancellationToken = default) =>
        ExecuteInTransactionAsync<int>(
            async (connection, transaction) =>
            {
                await action(connection, transaction);
                return 0;
            },
            cancellationToken);

    private void Configure(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            $"PRAGMA journal_mode=WAL; PRAGMA busy_timeout={BusyTimeoutMilliseconds}; PRAGMA foreign_keys=ON;";
        command.ExecuteNonQuery();
    }
}
