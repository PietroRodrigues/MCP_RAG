using System.Runtime.InteropServices;

namespace Alma.CLI;

/// <summary>
/// Gerenciamento do PATH do usuário: merge sem duplicação, preservando as demais entradas
/// (doc, seção 9 — instalação global) e notificando o sistema da mudança.
/// </summary>
public static class PathEnvironment
{
    private const int WmSettingChange = 0x001A;
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    public static bool ContainsEntry(string? currentUserPath, string directory)
    {
        if (string.IsNullOrWhiteSpace(currentUserPath))
        {
            return false;
        }

        return currentUserPath
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(entry => string.Equals(entry.TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adiciona o diretório ao PATH do usuário sem duplicar. Retorna false se já existia.</summary>
    public static bool AddUserEntry(string directory)
    {
        var current = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? string.Empty;

        var merged = MergeEntry(current, directory);

        if (merged is null)
        {
            return false;
        }

        Environment.SetEnvironmentVariable("Path", merged, EnvironmentVariableTarget.User);
        BroadcastChange();
        return true;
    }

    /// <summary>Remove o diretório do PATH do usuário. Retorna false se não existia.</summary>
    public static bool RemoveUserEntry(string directory)
    {
        var current = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User);

        if (string.IsNullOrWhiteSpace(current))
        {
            return false;
        }

        var updated = WithoutEntry(current, directory);

        if (updated == current)
        {
            return false;
        }

        Environment.SetEnvironmentVariable("Path", updated, EnvironmentVariableTarget.User);
        BroadcastChange();
        return true;
    }

    /// <summary>Faz o merge sem duplicação; <c>null</c> quando a entrada já existe (função pura).</summary>
    public static string? MergeEntry(string currentPath, string directory)
    {
        if (ContainsEntry(currentPath, directory))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(currentPath)
            ? directory
            : currentPath.TrimEnd(';') + ";" + directory;
    }

    /// <summary>Remove a entrada preservando as demais; retorna a entrada original se nada mudar (função pura).</summary>
    public static string WithoutEntry(string currentPath, string directory)
    {
        return string.Join(";", currentPath
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(entry => !string.Equals(entry.TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)));
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        int message,
        IntPtr wParam,
        string lParam,
        int flags,
        int timeout,
        out IntPtr result);

    private static void BroadcastChange()
    {
        try
        {
            _ = SendMessageTimeout(HwndBroadcast, WmSettingChange, IntPtr.Zero, "Environment", 2, 5000, out _);
        }
        catch (DllNotFoundException)
        {
            // Ambientes não-Windows: sem broadcast.
        }
    }
}
