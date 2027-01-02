using Alma.Contracts;
using Alma.ProcessManager;
using RAG.Infrastructure.Persistence;

namespace Alma.CLI;

/// <summary>
/// Instalação, atualização e desinstalação por usuário (doc, seções 9 e 15):
/// binários em %LOCALAPPDATA%\Alma\bin, PATH por usuário sem duplicação, e atualização que
/// NUNCA apaga dados (backup do SQLite antes de sobrescrever binários).
/// </summary>
public static class InstallCommands
{
    private static string BinDirectory => Path.Combine(AlmaPaths.RootDirectory, "bin");

    public static async Task<int> InstallAsync()
    {
        var source = ResolveSourceDirectory();
        if (source is null)
        {
            Console.Error.WriteLine("Binários de origem não localizados. Compile/public o projeto primeiro.");
            return 1;
        }

        AlmaPaths.EnsureRuntimeDirectories();
        Directory.CreateDirectory(BinDirectory);

        CopyBinaries(source, BinDirectory, overwrite: true);
        CopyServiceBinaries(BinDirectory);

        var added = PathEnvironment.AddUserEntry(BinDirectory);
        Console.WriteLine(added
            ? $"ALMA instalado em {BinDirectory} e adicionado ao PATH do usuário."
            : $"ALMA instalado em {BinDirectory} (PATH do usuário já continha o diretório).");
        Console.WriteLine("Abra um novo terminal para usar o comando global 'alma'.");

        await Task.CompletedTask;
        return 0;
    }

    public static async Task<int> UpdateAsync()
    {
        if (!Directory.Exists(BinDirectory))
        {
            Console.Error.WriteLine("Nenhuma instalação encontrada. Execute 'alma install' primeiro.");
            return 1;
        }

        var source = ResolveSourceDirectory();
        if (source is null)
        {
            Console.Error.WriteLine("Binários de origem não localizados para atualização.");
            return 1;
        }

        var manager = AlmaProcessManagerFactory.Create();
        var status = await manager.GetStatusAsync();
        var wasRunning = status.State is AlmaServiceState.Running or AlmaServiceState.Degraded;

        if (wasRunning)
        {
            Console.WriteLine("Encerrando serviço para atualizar binários...");
            await manager.StopAsync();
        }

        await BackupDatabaseAsync();

        // O próprio CLI em execução bloqueia a sobrescrita; Windows PERMITE renomear arquivos
        // em uso: padrão rename → copy → purge (doc, seção 15 — atualização sem perda de dados).
        var staging = Path.Combine(AlmaPaths.RootDirectory, "update-tmp");
        try
        {
            Directory.CreateDirectory(staging);
            CopyBinaries(source, staging, overwrite: true);
            CopyServiceBinaries(staging);
            Directory.CreateDirectory(BinDirectory);

            var pending = Directory.EnumerateFiles(staging, "*", SearchOption.TopDirectoryOnly)
                .Select(file => Path.GetFileName(file))
                .Where(name => !name.StartsWith("install.", StringComparison.OrdinalIgnoreCase)
                               && !name.StartsWith("uninstall.", StringComparison.OrdinalIgnoreCase));

            foreach (var name in pending)
            {
                var destination = Path.Combine(BinDirectory, name);

                if (File.Exists(destination))
                {
                    var replaced = destination + ".old";
                    File.Move(destination, replaced, overwrite: true);
                }

                File.Copy(Path.Combine(staging, name), destination, overwrite: true);
            }

            PurgeReplaced(BinDirectory);
            Console.WriteLine("Binários atualizados (dados, fontes, credenciais e logs preservados).");
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, recursive: true);
                }
            }
            catch (IOException)
            {
                // Limpeza de staging não pode bloquear o resultado da atualização.
            }
        }

        if (wasRunning)
        {
            Console.WriteLine("Reiniciando serviço...");
            await manager.StartAsync();
        }

        return 0;
    }

    /// <summary>Remove arquivos substituídos (.old) que não estejam mais em uso.</summary>
    private static void PurgeReplaced(string directory)
    {
        foreach (var oldFile in Directory.EnumerateFiles(directory, "*.old", SearchOption.TopDirectoryOnly))
        {
            try
            {
                File.Delete(oldFile);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Arquivos ainda mapeados pelo próprio processo em execução: a limpeza
                // ocorre em uma atualização futura. Não é falha da atualização.
            }
        }
    }

    public static async Task<int> UninstallAsync(string[] args)
    {
        var purgeData = args.Any(arg => arg.Equals("--purge-data", StringComparison.OrdinalIgnoreCase));

        var manager = AlmaProcessManagerFactory.Create();
        await manager.StopAsync();
        AutostartCommand.Run(["disable"]);

        var removedFromPath = PathEnvironment.RemoveUserEntry(BinDirectory);

        if (Directory.Exists(BinDirectory))
        {
            Directory.Delete(BinDirectory, recursive: true);
        }

        Console.WriteLine(removedFromPath
            ? "ALMA desinstalado (binários removidos e PATH do usuário limpo)."
            : "ALMA desinstalado (binários removidos; PATH do usuário não continha a entrada).");

        if (purgeData)
        {
            Console.WriteLine("AVISO: --purge-data apaga memórias, fontes, credenciais e backups — pedido explícito detectado.");
            // Segurança intencional: remoção de dados exige confirmação interativa.
            Console.Write("Confirme digitando 'APAGAR': ");
            var confirmation = Console.ReadLine();
            if (string.Equals(confirmation?.Trim(), "APAGAR", StringComparison.Ordinal))
            {
                foreach (var directory in new[] { AlmaPaths.DataDirectory, AlmaPaths.LogsDirectory, AlmaPaths.BackupsDirectory, AlmaPaths.RuntimeDirectory })
                {
                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, recursive: true);
                    }
                }
                Console.WriteLine("Dados do usuário removidos.");
            }
            else
            {
                Console.WriteLine("Confirmação não recebida: dados preservados.");
            }
        }
        else
        {
            Console.WriteLine($"Dados preservados em {AlmaPaths.RootDirectory} (use --purge-data com confirmação para apagar).");
        }

        return 0;
    }

    private static string? ResolveSourceDirectory()
    {
        // Em desenvolvimento, o serviço e o CLI compilam em diretórios irmãos.
        var cliDirectory = AppContext.BaseDirectory;
        var serviceDll = AlmaServiceLocator.ResolveExecutable();

        if (serviceDll is not null && serviceDll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(serviceDll);
        }

        return cliDirectory;
    }

    private static void CopyBinaries(string source, string target, bool overwrite)
    {
        Directory.CreateDirectory(target);

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.TopDirectoryOnly))
        {
            var destination = Path.Combine(target, Path.GetFileName(file));
            File.Copy(file, destination, overwrite);
        }
    }

    private static void CopyServiceBinaries(string target)
    {
        var serviceExecutable = AlmaServiceLocator.ResolveExecutable();
        if (serviceExecutable is null || serviceExecutable.StartsWith(target, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var serviceDirectory = Path.GetDirectoryName(serviceExecutable)!;
        CopyBinaries(serviceDirectory, target, overwrite: true);
    }

    /// <summary>Backup consistente do SQLite com o serviço parado (doc, seção 15).</summary>
    private static async Task BackupDatabaseAsync()
    {
        var databasePath = await AlmaDatabaseLocator.ResolveAsync();

        if (!File.Exists(databasePath))
        {
            Console.WriteLine("Banco de dados inexistente: nada a fazer backup.");
            return;
        }

        Directory.CreateDirectory(AlmaPaths.BackupsDirectory);
        var destination = Path.Combine(AlmaPaths.BackupsDirectory, $"rag-{DateTime.UtcNow:yyyyMMdd-HHmmss}.db");
        File.Copy(databasePath, destination, overwrite: false);
        Console.WriteLine($"Backup do banco: {destination}");
    }
}
