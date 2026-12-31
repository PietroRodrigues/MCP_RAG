using RAG.Domain.Enums;

namespace RAG.Memory;

/// <summary>
/// Classificador inicial por regras (seção 5 do ArquiteturaBase). Heurísticas léxicas simples,
/// determinísticas e documentadas: servem para dar ponto de partida auditável até que um
/// classificador mais robusto (por exemplo, baseado em modelo local) substitua esta implementação.
/// </summary>
public static class MemoryClassifier
{
    private static readonly string[] ProceduralMarkers =
    [
        "prefiro", "preferência", "sempre", "nunca", "padrão", "processo", "fluxo", "como trabalho", "estilo",
    ];

    private static readonly string[] EpisodicMarkers =
    [
        "decidimos", "decisão", "escolhemos", "resolvido", "corrigido", "migramos", "aconteceu", "incidente",
    ];

    private static readonly string[] ContextualMarkers =
    [
        "projeto", "repositório", "fase", "etapa", "pendência", "arquitetura do", "escopo",
    ];

    /// <summary>
    /// Classifica o conteúdo. Um rótulo informado explicitamente tem precedência sobre as heurísticas.
    /// </summary>
    public static MemoryCategory Classify(string content, MemoryCategory? explicitCategory = null)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (explicitCategory is { } category)
        {
            return category;
        }

        var normalized = content.ToLowerInvariant();

        if (ContainsAny(normalized, ProceduralMarkers))
        {
            return MemoryCategory.Procedural;
        }

        if (ContainsAny(normalized, EpisodicMarkers))
        {
            return MemoryCategory.Episodic;
        }

        if (ContainsAny(normalized, ContextualMarkers))
        {
            return MemoryCategory.Contextual;
        }

        return MemoryCategory.Semantic;
    }

    /// <summary>Indica se a categoria foi inferida por heurística (confiança menor que rótulo explícito).</summary>
    public static bool IsInferred(string content, MemoryCategory? explicitCategory) => explicitCategory is null;

    private static bool ContainsAny(string normalized, string[] markers) =>
        markers.Any(marker => normalized.Contains(marker, StringComparison.Ordinal));
}
