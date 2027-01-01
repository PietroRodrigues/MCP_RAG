using Alma.Contracts;

namespace Alma.Tray.Windows;

/// <summary>
/// "Abrir ao iniciar": atalho .cmd na pasta Startup do usuário (sem privilégios administrativos).
/// O comando da bandeja "Sair" NUNCA afeta este atalho nem o serviço.
/// </summary>
public static class StartupShortcut
{
    public static string StartupDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Start Menu", "Programs", "Startup");

    /// <summary>Caminho do atalho para o executável informado (função pura, testável).</summary>
    public static string ShortcutPath(string executablePath) =>
        Path.Combine(StartupDirectory, "ALMA Tray.cmd");

    /// <summary>Conteúdo do atalho (função pura, testável).</summary>
    public static string ShortcutContent(string executablePath) =>
        $"@echo off{Environment.NewLine}start \"\" \"{executablePath}\"{Environment.NewLine}";

    public static bool IsEnabled()
    {
        return OperatingSystem.IsWindows() && File.Exists(ShortcutPath("alma-tray.exe"));
    }

    public static void Enable(string executablePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(StartupDirectory);
        File.WriteAllText(ShortcutPath(executablePath), ShortcutContent(executablePath));
    }

    public static void Disable()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = ShortcutPath("alma-tray.exe");
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
