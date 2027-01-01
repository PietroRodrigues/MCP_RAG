namespace RAG.Ingestion;

/// <summary>
/// Resolve caminhos de forma segura dentro de uma raiz autorizada (seção 11 do ArquiteturaBase):
/// rejeita caminho absoluto, segmentos de retorno e links simbólicos/reparse points em QUALQUER
/// nível do caminho — incluindo diretórios ancestrais — cujo destino escape da raiz.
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

        // Validação em todos os níveis: cada componente (ancestrais + caminho final) é resolvido
        // e nenhum destino imediato ou final pode escapar da raiz autorizada.
        var segments = relativePath.Trim().Split('/', '\\', StringSplitOptions.RemoveEmptyEntries);
        var current = rootFull;
        string? resolvedFinal = null;

        for (var index = 0; index < segments.Length; index++)
        {
            current = Path.Combine(current, segments[index]);

            var (immediate, final) = ResolveLinkTargets(current);

            var isFinalSegment = index == segments.Length - 1;

            foreach (var target in new[] { immediate, final })
            {
                if (target is null)
                {
                    continue;
                }

                var full = Path.GetFullPath(target.FullName);

                if (!IsUnder(rootFull, full))
                {
                    reason = isFinalSegment
                        ? "Link simbólico aponta para fora da raiz autorizada."
                        : "Link simbólico em diretório ancestral aponta para fora da raiz autorizada.";
                    return false;
                }
            }

            if (isFinalSegment && final is not null)
            {
                resolvedFinal = Path.GetFullPath(final.FullName);
            }
        }

        absolutePath = resolvedFinal ?? candidateFull;
        return true;
    }

    private static (FileSystemInfo? Immediate, FileSystemInfo? Final) ResolveLinkTargets(string path)
    {
        FileSystemInfo info = Directory.Exists(path)
            ? new DirectoryInfo(path)
            : new FileInfo(path);

        if (!info.Exists)
        {
            return (null, null);
        }

        try
        {
            var immediate = info.ResolveLinkTarget(returnFinalTarget: false);
            var final = info.ResolveLinkTarget(returnFinalTarget: true);
            return (immediate, final);
        }
        catch (IOException)
        {
            // Link inválido ou inacessível: tratado como caminho não resolvido.
            return (null, null);
        }
        catch (UnauthorizedAccessException)
        {
            return (null, null);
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
