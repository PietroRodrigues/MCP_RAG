using RAG.Domain.Exceptions;

namespace RAG.Domain.ValueObjects;

/// <summary>
/// Escopo de projeto ao qual uma memória, documento ou consulta pertence.
/// Todo acesso a conhecimento é resolvido e filtrado por escopo (seções 9 e 11 do ArquiteturaBase).
/// </summary>
public sealed record ProjectScope
{
    private const int MaxNameLength = 128;

    private ProjectScope(string name)
    {
        Name = name;
    }

    /// <summary>Nome normalizado do projeto.</summary>
    public string Name { get; }

    /// <summary>Cria um escopo validado, normalizando espaços e rejeitando nome vazio ou excessivo.</summary>
    public static ProjectScope Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var normalized = name.Trim();

        if (normalized.Length == 0)
        {
            throw new DomainRuleException("Escopo de projeto não pode ser vazio.");
        }

        if (normalized.Length > MaxNameLength)
        {
            throw new DomainRuleException($"Escopo de projeto excede {MaxNameLength} caracteres.");
        }

        return new ProjectScope(normalized);
    }

    public override string ToString() => Name;
}
