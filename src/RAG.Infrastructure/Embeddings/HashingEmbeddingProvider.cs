using System.Text;
using RAG.Domain.Contracts;

namespace RAG.Infrastructure.Embeddings;

/// <summary>
/// Provider de embeddings determinístico e totalmente local (ADR-0007): hashing de tokens com
/// função FNV-1a estável e normalização L2. Não depende de rede, de modelo externo nem de estado
/// entre execuções — o mesmo texto produz sempre o mesmo vetor.
/// </summary>
public sealed class HashingEmbeddingProvider : IEmbeddingProvider
{
    public const int DefaultDimensions = 256;

    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private readonly int _dimensions;

    public HashingEmbeddingProvider(int dimensions = DefaultDimensions)
    {
        if (dimensions <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dimensions), "Dimensão do vetor deve ser positiva.");
        }

        _dimensions = dimensions;
    }

    /// <inheritdoc />
    public int Dimensions => _dimensions;

    /// <inheritdoc />
    public Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken cancellationToken = default) =>
        Task.FromResult(Embed(text));

    /// <summary>
    /// Gera o vetor de forma síncrona e determinística. Texto vazio produz vetor nulo (sem significado
    /// semântico); quem consome não deve vetorizar fragmento vazio.
    /// </summary>
    public ReadOnlyMemory<float> Embed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var vector = new float[_dimensions];
        var tokenCount = 0;

        foreach (var token in EnumerateTokens(text))
        {
            var hash = Hash(token);
            var index = (int)(hash % (ulong)_dimensions);
            var sign = (hash & 0x8000_0000UL) == 0 ? 1f : -1f;

            vector[index] += sign;
            tokenCount++;
        }

        if (tokenCount == 0)
        {
            return vector;
        }

        Normalize(vector);
        return vector;
    }

    /// <summary>Extrai tokens alfanuméricos em minúsculas, tornando o hashing insensível a caixa e pontuação.</summary>
    private static IEnumerable<string> EnumerateTokens(string text)
    {
        var builder = new StringBuilder();

        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            if (builder.Length > 0)
            {
                yield return builder.ToString();
                builder.Clear();
            }
        }

        if (builder.Length > 0)
        {
            yield return builder.ToString();
        }
    }

    private static ulong Hash(string token)
    {
        var bytes = Encoding.UTF8.GetBytes(token);

        var hash = FnvOffsetBasis;
        foreach (var value in bytes)
        {
            hash ^= value;
            hash *= FnvPrime;
        }

        return hash;
    }

    private void Normalize(float[] vector)
    {
        var sumOfSquares = 0d;

        foreach (var value in vector)
        {
            sumOfSquares += (double)value * value;
        }

        if (sumOfSquares <= 0d)
        {
            return;
        }

        var norm = Math.Sqrt(sumOfSquares);

        for (var index = 0; index < vector.Length; index++)
        {
            vector[index] = (float)(vector[index] / norm);
        }
    }
}
