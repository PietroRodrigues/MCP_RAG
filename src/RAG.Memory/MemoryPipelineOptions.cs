using RAG.Domain.Exceptions;

namespace RAG.Memory;

/// <summary>
/// Limiares e regras do ciclo de vida da memória (seção 5 do ArquiteturaBase).
/// Valores default mantêm o comportamento conservador: consolidar duplicatas altas,
/// relacionar similitudes médias e enviar para revisão tudo que for pouco confiável.
/// </summary>
public sealed record MemoryPipelineOptions
{
    public const double DefaultDuplicateThreshold = 0.92;
    public const double DefaultRelatedThreshold = 0.75;
    public const double DefaultMinimumConfidenceForActive = 0.5;
    public const int DefaultMinimumContentLength = 12;
    public const int DefaultRecallDepth = 5;

    private MemoryPipelineOptions(
        double duplicateThreshold,
        double relatedThreshold,
        double minimumConfidenceForActive,
        int minimumContentLength,
        int recallDepth)
    {
        DuplicateThreshold = duplicateThreshold;
        RelatedThreshold = relatedThreshold;
        MinimumConfidenceForActive = minimumConfidenceForActive;
        MinimumContentLength = minimumContentLength;
        RecallDepth = recallDepth;
    }

    /// <summary>Similaridade mínima para tratar a memória como duplicata e consolidar.</summary>
    public double DuplicateThreshold { get; }

    /// <summary>Similaridade mínima para registrar vínculo de relacionamento.</summary>
    public double RelatedThreshold { get; }

    /// <summary>Confiança mínima para tornar a memória vigente sem revisão.</summary>
    public double MinimumConfidenceForActive { get; }

    /// <summary>Tamanho mínimo de conteúdo para ser considerado memória permanente.</summary>
    public int MinimumContentLength { get; }

    /// <summary>Quantidade de memórias recuperadas na comparação de duplicidade.</summary>
    public int RecallDepth { get; }

    public static MemoryPipelineOptions Default { get; } = Create(
        DefaultDuplicateThreshold,
        DefaultRelatedThreshold,
        DefaultMinimumConfidenceForActive,
        DefaultMinimumContentLength,
        DefaultRecallDepth);

    public static MemoryPipelineOptions Create(
        double duplicateThreshold,
        double relatedThreshold,
        double minimumConfidenceForActive,
        int minimumContentLength,
        int recallDepth)
    {
        ValidateThreshold(duplicateThreshold, nameof(duplicateThreshold));
        ValidateThreshold(relatedThreshold, nameof(relatedThreshold));
        ValidateThreshold(minimumConfidenceForActive, nameof(minimumConfidenceForActive));

        if (relatedThreshold > duplicateThreshold)
        {
            throw new DomainRuleException("Limiar de relacionamento não pode exceder o limiar de duplicidade.");
        }

        if (minimumContentLength <= 0)
        {
            throw new DomainRuleException("Tamanho mínimo de conteúdo deve ser positivo.");
        }

        if (recallDepth <= 0)
        {
            throw new DomainRuleException("Profundidade de recall deve ser positiva.");
        }

        return new MemoryPipelineOptions(
            duplicateThreshold,
            relatedThreshold,
            minimumConfidenceForActive,
            minimumContentLength,
            recallDepth);
    }

    private static void ValidateThreshold(double value, string parameterName)
    {
        if (double.IsNaN(value) || value is < 0d or > 1d)
        {
            throw new DomainRuleException($"{parameterName} deve estar entre 0 e 1.");
        }
    }
}
