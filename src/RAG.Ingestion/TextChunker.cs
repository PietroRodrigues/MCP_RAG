using RAG.Domain.ValueObjects;

namespace RAG.Ingestion;

/// <summary>
/// Divide texto normalizado em fragmentos com sobreposição configurável (etapa 6 do pipeline de ingestão).
/// A fragmentação é determinística: mesma entrada e mesma política produzem sempre o mesmo resultado.
/// </summary>
public static class TextChunker
{
    public static IReadOnlyList<string> Chunk(string text, ChunkingPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(policy);

        if (text.Length == 0)
        {
            return [];
        }

        var chunks = new List<string>();
        var step = policy.MaxCharacters - policy.OverlapCharacters;
        var start = 0;

        while (start < text.Length)
        {
            var length = Math.Min(policy.MaxCharacters, text.Length - start);
            var chunk = text.Substring(start, length).Trim();

            if (chunk.Length > 0)
            {
                chunks.Add(chunk);
            }

            if (start + length >= text.Length)
            {
                break;
            }

            start += step;
        }

        return chunks;
    }
}
