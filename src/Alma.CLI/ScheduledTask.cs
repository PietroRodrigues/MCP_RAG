using System.Diagnostics;

namespace Alma.CLI;

/// <summary>
/// Acesso à Tarefa Agendada do Windows para autostart por usuário (sem privilégios administrativos).
/// </summary>
public static class ScheduledTask
{
    public const string Service = "ALMA Service";

    public static bool? Exists(string taskName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var (code, _) = RunSchtasks($"/Query /TN \"{taskName}\"");
        return code == 0;
    }

    public static (int Code, string Output) Create(string taskName, string triggerCommand) =>
        RunSchtasks($"/Create /TN \"{taskName}\" /TR \"{triggerCommand}\" /SC ONLOGON /RL LIMITED /F");

    public static (int Code, string Output) Delete(string taskName) =>
        RunSchtasks($"/Delete /TN \"{taskName}\" /F");

    public static (int Code, string Output) RunSchtasks(string arguments)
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
