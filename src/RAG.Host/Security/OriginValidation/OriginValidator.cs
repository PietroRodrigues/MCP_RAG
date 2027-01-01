using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.OriginValidation;

/// <summary>
/// Valida origens contra lista de permitidos com suporte a wildcards na porta.
/// </summary>
public interface IOriginValidator
{
    bool IsAllowed(string origin, IReadOnlyList<string> allowedPatterns);
}

public sealed class OriginValidator : IOriginValidator
{
    public bool IsAllowed(string origin, IReadOnlyList<string> allowedPatterns)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return false;

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
            return false;

        // Normaliza: scheme://host:port
        var normalizedOrigin = $"{originUri.Scheme}://{originUri.Host}";
        if (!originUri.IsDefaultPort)
        {
            normalizedOrigin += $":{originUri.Port}";
        }

        foreach (var pattern in allowedPatterns)
        {
            if (MatchesPattern(normalizedOrigin, pattern))
                return true;
        }

        return false;
    }

    private static bool MatchesPattern(string origin, string pattern)
    {
        if (string.Equals(origin, pattern, StringComparison.OrdinalIgnoreCase))
            return true;

        // Suporte a wildcard na porta: "http://localhost:*"
        if (pattern.EndsWith(":*", StringComparison.Ordinal))
        {
            var patternBase = pattern[..^1]; // Remove o "*"
            return origin.StartsWith(patternBase, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}