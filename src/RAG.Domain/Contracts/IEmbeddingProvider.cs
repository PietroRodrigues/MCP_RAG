namespace RAG.Domain.Contracts;

/// <summary>
/// Geração de vetores de embeddings. Implementações devem operar localmente (ADR-0007):
/// provedores remotos permanecem desabilitados por configuração.
/// </summary>
public interface IEmbeddingProvider
{
    /// <summary>Dimensão do vetor produzido; constante para uma mesma implementação.</summary>
    int Dimensions { get; }

    /// <summary>Gera o vetor correspondente ao texto informado.</summary>
    Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken cancellationToken = default);
}
