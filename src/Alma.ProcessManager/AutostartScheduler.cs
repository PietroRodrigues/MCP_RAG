using System.Diagnostics;

namespace Alma.ProcessManager;

/// <summary>
/// Inicialização automática por Tarefa Agendada do Windows, por usuário e sem privilégios
/// administrativos (doc, seção 7 Modo B). Único mecanismo de autostart do produto — CLI e
/// bandeja compartilham esta implementação (sem duplicação).
/// </summary>
public static class AutostartScheduler
{
    public const string ServiceTaskName = "ALMA Service";

    public static bool? Exists(string taskName = ServiceTaskName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var (code, _) = RunSchtasks($"/Query /TN \"{taskName}\"");
        return code == 0;
    }

    public static (int Code, string Output) Create(string triggerCommand, string taskName = ServiceTaskName) =>
        RunSchtasks($"/Create /TN \"{taskName}\" /TR \"{triggerCommand}\" /SC ONLOGON /RL LIMITED /F");

    public static (int Code, string Output) Delete(string taskName = ServiceTaskName) =>
        RunSchtasks($"/Delete /TN \"{taskName}\" /F");

    /// <summary>Linha de comando executada pela tarefa, dependendo da forma do binário do serviço.</summary>
    public static string? ResolveTriggerCommand()
    {
        var executable = AlmaServiceLocator.ResolveExecutable();

        if (executable is null)
        {
            return null;
        }

        return executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? $"\"{executable}\""
            : $"dotnet \"{executable}\"";
    }

    private static (int Code, string Output) RunSchtasks(string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "schtasks",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return (-1, "não foi possível iniciar schtasks");
        }

        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }
}
