using RAG.Domain.Enums;

namespace RAG.Ingestion;

/// <summary>
/// Identifica o tipo de documento pela extensão (etapa 5 do pipeline de ingestão).
/// Extensões desconhecidas retornam <see cref="DocumentKind.Unknown"/> e são registradas,
/// nunca descartadas silenciosamente.
/// </summary>
public static class DocumentKindDetector
{
    private static readonly HashSet<string> MarkdownExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md",
        ".markdown",
    };

    private static readonly HashSet<string> PlainTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt",
        ".text",
    };

    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs",
        ".fs",
        ".vb",
        ".js",
        ".ts",
        ".tsx",
        ".jsx",
        ".py",
        ".java",
        ".go",
        ".rs",
        ".c",
        ".h",
        ".cpp",
        ".hpp",
        ".rb",
        ".php",
        ".sql",
        ".ps1",
        ".sh",
        ".json",
        ".xml",
        ".yml",
        ".yaml",
        ".toml",
        ".ini",
        ".csproj",
        ".props",
        ".targets",
    };

    public static DocumentKind Detect(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var extension = Path.GetExtension(path);

        if (MarkdownExtensions.Contains(extension))
        {
            return DocumentKind.Markdown;
        }

        if (PlainTextExtensions.Contains(extension))
        {
            return DocumentKind.PlainText;
        }

        if (CodeExtensions.Contains(extension))
        {
            return DocumentKind.Code;
        }

        return DocumentKind.Unknown;
    }
}
