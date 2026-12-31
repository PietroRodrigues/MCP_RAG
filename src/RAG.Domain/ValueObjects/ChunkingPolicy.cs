using RAG.Domain.Exceptions;

namespace RAG.Domain.ValueObjects;

/// <summary>
/// Política de fragmentação de documentos (seção 6 do ArquiteturaBase): tamanho máximo do fragmento
/// e sobreposição entre fragmentos consecutivos, mantendo contexto entre fronteiras.
/// </summary>
public sealed record ChunkingPolicy
{
    public const int DefaultMaxCharacters = 1_200;
    public const int DefaultOverlapCharacters = 150;

    private ChunkingPolicy(int maxCharacters, int overlapCharacters)
    {
        MaxCharacters = maxCharacters;
        OverlapCharacters = overlapCharacters;
    }

    /// <summary>Tamanho máximo, em caracteres, de cada fragmento.</summary>
    public int MaxCharacters { get; }

    /// <summary>Quantidade de caracteres reaproveitados do fragmento anterior.</summary>
    public int OverlapCharacters { get; }

    public static ChunkingPolicy Default { get; } = Create(DefaultMaxCharacters, DefaultOverlapCharacters);

    public static ChunkingPolicy Create(int maxCharacters, int overlapCharacters)
    {
        if (maxCharacters <= 0)
        {
            throw new DomainRuleException("Tamanho máximo do fragmento deve ser positivo.");
        }

        if (overlapCharacters < 0)
        {
            throw new DomainRuleException("Sobreposição não pode ser negativa.");
        }

        if (overlapCharacters >= maxCharacters)
        {
            throw new DomainRuleException("Sobreposição deve ser menor que o tamanho máximo do fragmento.");
        }

        return new ChunkingPolicy(maxCharacters, overlapCharacters);
    }
}
