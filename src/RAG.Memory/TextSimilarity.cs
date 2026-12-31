namespace RAG.Memory;

/// <summary>
/// Similaridade léxica por Jaccard sobre tokens alfanuméricos normalizados.
/// Medida determinística, transparente e sem dependência externa, usada para confirmar
/// duplicidade e relacionamento entre memórias.
/// </summary>
public static class TextSimilarity
{
    public static double Jaccard(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        var leftTokens = Tokenize(left);
        var rightTokens = Tokenize(right);

        if (leftTokens.Count == 0 && rightTokens.Count == 0)
        {
            return 1d;
        }

        if (leftTokens.Count == 0 || rightTokens.Count == 0)
        {
            return 0d;
        }

        var intersection = leftTokens.Count(rightToken => rightTokens.Contains(rightToken, StringComparer.Ordinal));
        var union = leftTokens.Count + rightTokens.Count - intersection;

        return union == 0 ? 0d : (double)intersection / union;
    }

    private static HashSet<string> Tokenize(string text)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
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
                tokens.Add(builder.ToString());
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            tokens.Add(builder.ToString());
        }

        return tokens;
    }
}
