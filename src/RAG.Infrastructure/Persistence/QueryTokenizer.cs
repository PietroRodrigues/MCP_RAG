namespace RAG.Infrastructure.Persistence;

/// <summary>
/// Tokenização de consultas para busca lexical, com limites de segurança para expressões FTS5.
/// </summary>
internal static class QueryTokenizer
{
    private const int MaxTokens = 16;

    public static IReadOnlyList<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var tokens = new List<string>();
        var builder = new System.Text.StringBuilder();

        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            if (builder.Length > 0)
            {
                AddToken(tokens, builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            AddToken(tokens, builder.ToString());
        }

        return tokens;
    }

    private static void AddToken(List<string> tokens, string token)
    {
        if (token.Length > 0 && token.Length <= 64 && !tokens.Contains(token, StringComparer.Ordinal))
        {
            tokens.Add(token);
        }
    }
}
