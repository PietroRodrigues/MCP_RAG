namespace RAG.Ingestion;

/// <summary>
/// Resolve caminhos de forma segura dentro de uma raiz autorizada (seção 11 do ArquiteturaBase):
/// rejeita caminho absoluto, segmentos de retorno e links simbólicos que escapem da raiz.
/// </summary>
public static class SourcePathGuard
{
    public static bool TryResolve(string rootPath, string relativePath, out string absolutePath, out string? reason)
    {
        absolutePath = string.Empty;
        reason = null;

        if (string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(relativePath))
        {
            reason = "Raiz ou caminho relativo vazio.";
            return false;
        }

        string rootFull;
        string candidateFull;

        try
        {
            rootFull = NormalizeRoot(Path.GetFullPath(rootPath.Trim()));
            candidateFull = Path.GetFullPath(Path.Combine(rootFull, relativePath.Trim()));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            reason = $"Caminho inválido: {exception.Message}";
            return false;
        }

        if (!IsUnder(rootFull, candidateFull))
        {
            reason = "Caminho fora da raiz autorizada.";
            return false;
        }

        var resolved = ResolveLinkTarget(candidateFull);

        if (resolved is not null && !IsUnder(rootFull, resolved))
        {
            reason = "Link simbólico aponta para fora da raiz autorizada.";
            return false;
        }

        absolutePath = resolved ?? candidateFull;
        return true;
    }

    private static string? ResolveLinkTarget(string path)
    {
        var fileInfo = new FileInfo(path);

        if (!fileInfo.Exists)
        {
            return null;
        }

        try
        {
            var target = fileInfo.ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? null : Path.GetFullPath(target.FullName);
        }
        catch (IOException)
        {
            // Link inválido ou inacessível: tratado como caminho não resolvido.
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string NormalizeRoot(string root)
    {
        var trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return trimmed.Length == 0
            ? root
            : trimmed;
    }

    private static bool IsUnder(string root, string path)
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (path.Equals(root, comparison))
        {
            return true;
        }

        return path.StartsWith(root + Path.DirectorySeparatorChar, comparison)
               || path.StartsWith(root + Path.AltDirectorySeparatorChar, comparison);
    }
}
