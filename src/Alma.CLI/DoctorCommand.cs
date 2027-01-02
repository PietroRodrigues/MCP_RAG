using Alma.Contracts;
using Alma.ProcessManager;
using RAG.Infrastructure.Persistence;

namespace Alma.CLI;

/// <summary>
/// Diagnóstico da instalação (doc, seção 16): instalação, versão, caminhos, banco, migrações,
/// processos, porta HTTP, health check, autostart e logs recentes. Não expõe segredos.
/// </summary>
public static class DoctorCommand
{
    public static async Task<int> RunAsync()
    {
        var failures = 0;

        void Check(string label, bool ok, string? detail = null)
        {
            if (!ok)
            {
                failures++;
            }

            Console.WriteLine($"[{(ok ? "OK" : "FALHA")}] {label}{(detail is null ? string.Empty : $" — {detail}")}");
        }

        var manager = AlmaProcessManagerFactory.Create();
        var status = await manager.GetStatusAsync();

        var serviceExecutable = AlmaServiceLocator.ResolveExecutable();
        Check("Executável do serviço localizado", serviceExecutable is not null, serviceExecutable);

        Check("Diretórios de runtime por usuário", Directory.Exists(AlmaPaths.RuntimeDirectory) || serviceExecutable is null, AlmaPaths.RootDirectory);

        Check("Processo do serviço", status.ProcessId is not null, status.ProcessId?.ToString() ?? "nenhum PID persistido");

        Check("Health check HTTP", status.State is AlmaServiceState.Running,
            status.State is AlmaServiceState.Running ? $"versão {status.Version}" : status.Detail ?? "serviço parado");

        // Banco e migrações: abre o banco real e valida schema essencial.
        try
        {
            var databasePath = await AlmaDatabaseLocator.ResolveAsync();
            var exists = File.Exists(databasePath);
            Check("Banco SQLite presente", exists, databasePath);

            if (exists)
            {
                var database = new SqliteDatabase(databasePath);
                var schemaOk = await ValidateSchemaAsync(database);
                Check("Migrações (schema essencial)", schemaOk, schemaOk ? "memories, documents, sources, harness_credentials" : "tabelas ausentes");
            }
        }
        catch (Exception exception)
        {
            Check("Banco SQLite", false, exception.Message);
        }

        var binDirectory = Path.Combine(AlmaPaths.RootDirectory, "bin");
        var installed = Directory.Exists(binDirectory);
        var pathOk = installed && PathEnvironment.ContainsEntry(
            Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User),
            binDirectory);
        Check("PATH do usuário aponta para a instalação", pathOk,
            installed ? binDirectory : "não instalado (uso em desenvolvimento)");

        var taskQuery = AutostartScheduler.Exists();
        // Autostart é OPCIONAL: desabilitada não é falha de instalação (doc, seção 16).
        Console.WriteLine($"[INFO] Inicialização automática (agendador) — {(taskQuery is null ? "não suportada nesta plataforma" : taskQuery.Value ? "habilitada" : "desabilitada (opcional)")}");

        var logs = Directory.Exists(AlmaPaths.LogsDirectory)
            ? Directory.EnumerateFiles(AlmaPaths.LogsDirectory, "service-*.log")
                .OrderDescending(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()
            : null;
        Check("Logs recentes", logs is not null, logs ?? "nenhum registro gravado ainda");

        return failures == 0 ? 0 : 1;
    }

    private static async Task<bool> ValidateSchemaAsync(SqliteDatabase database)
    {
        return await database.ExecuteInTransactionAsync(async (connection, _) =>
        {
            const string sql = """
                SELECT COUNT(*) FROM sqlite_master
                 WHERE type = 'table'
                   AND name IN ('memories','memories_fts','documents','chunks','chunks_fts','sources','harness_credentials');
                """;

            await using var command = connection.CreateCommand();
            command.Transaction = _;
            command.CommandText = sql;
            var count = Convert.ToInt64(await command.ExecuteScalarAsync());
            return count >= 7;
        });
    }
}
