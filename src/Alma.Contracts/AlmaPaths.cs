namespace Alma.Contracts;

/// <summary>
/// Caminhos e nomes de IPC compartilhados entre CLI, gerenciador de processos, serviço e bandeja.
/// Dados e runtime ficam por usuário em %LOCALAPPDATA%\Alma (doc, seção 14).
/// </summary>
public static class AlmaPaths
{
    /// <summary>Raiz dos dados por usuário.</summary>
    public static string RootDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Alma");

    /// <summary>Estado de runtime (PID, locks) — volátil por natureza.</summary>
    public static string RuntimeDirectory { get; } = Path.Combine(RootDirectory, "runtime");

    /// <summary>Logs gravados pelo gerenciador de processos (stdout/stderr do serviço).</summary>
    public static string LogsDirectory { get; } = Path.Combine(RootDirectory, "logs");

    /// <summary>Arquivo com o PID da instância em execução.</summary>
    public static string PidFilePath { get; } = Path.Combine(RuntimeDirectory, "service.pid");

    /// <summary>Banco de dados persistente (memórias, fontes, credenciais).</summary>
    public static string DataDirectory { get; } = Path.Combine(RootDirectory, "data");

    /// <summary>Backups consistentes para atualização.</summary>
    public static string BackupsDirectory { get; } = Path.Combine(RootDirectory, "backups");

    public static void EnsureRuntimeDirectories()
    {
        Directory.CreateDirectory(RuntimeDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }
}

/// <summary>
/// Canais de IPC local entre componentes ALMA (por sessão de usuário, sem rede).
/// </summary>
public static class AlmaIpc
{
    /// <summary>
    /// Evento de encerramento gracioso: o serviço aguarda este evento; o gerenciador (CLI/bandeja)
    /// sinaliza para iniciar o desligamento controlado.
    /// </summary>
    public const string ShutdownEventName = @"Local\Alma.Service.Shutdown";

    /// <summary>Variável de ambiente usada para propagar o nome do evento ao processo do serviço.</summary>
    public const string ShutdownEventEnvironmentVariable = "ALMA_SHUTDOWN_EVENT";
}
