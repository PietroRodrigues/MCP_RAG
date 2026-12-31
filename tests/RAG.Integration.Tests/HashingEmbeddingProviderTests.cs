using RAG.Infrastructure.Embeddings;

namespace RAG.Integration.Tests;

public class HashingEmbeddingProviderTests
{
    [Fact]
    public async Task EmbedAsync_produce_vector_com_dimensao_constante()
    {
        var provider = new HashingEmbeddingProvider(dimensions: 128);

        var embedding = await provider.EmbedAsync("arquitetura SQLite com FTS5");

        Assert.Equal(128, provider.Dimensions);
        Assert.Equal(128, embedding.Length);
    }

    [Fact]
    public async Task EmbedAsync_e_deterministico_para_a_mesma_entrada()
    {
        var provider = new HashingEmbeddingProvider();
        const string text = "O RAG armazena conhecimento persistente em SQLite local.";

        var first = await provider.EmbedAsync(text);
        var second = await provider.EmbedAsync(text);

        Assert.Equal(first.ToArray(), second.ToArray());
    }

    [Fact]
    public async Task EmbedAsync_normaliza_o_vetor_para_norma_unidade()
    {
        var provider = new HashingEmbeddingProvider();

        var embedding = await provider.EmbedAsync("palavras repetidas palavra palavras");

        var norm = Math.Sqrt(embedding.ToArray().Sum(value => (double)value * value));

        Assert.Equal(1d, norm, precision: 6);
    }

    [Fact]
    public async Task Textos_com_tokens_compartilhados_sao_mais_similares_que_textos_distintos()
    {
        var provider = new HashingEmbeddingProvider();

        var baseVector = await provider.EmbedAsync("arquitetura do projeto usa SQLite local");
        var similar = await provider.EmbedAsync("arquitetura do projeto usa SQLite local com WAL");
        var distinta = await provider.EmbedAsync("pipeline de ingestão de arquivos markdown");

        Assert.True(CosineSimilarity(baseVector, similar) > CosineSimilarity(baseVector, distinta));
    }

    [Fact]
    public async Task Texto_vazio_produce_vetor_nulo()
    {
        var provider = new HashingEmbeddingProvider();

        var embedding = await provider.EmbedAsync("   ");

        Assert.All(embedding.ToArray(), value => Assert.Equal(0f, value));
    }

    [Fact]
    public void Constructor_com_dimensao_invalida_lança_exceção()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HashingEmbeddingProvider(dimensions: 0));
    }

    private static double CosineSimilarity(ReadOnlyMemory<float> left, ReadOnlyMemory<float> right)
    {
        var dot = 0d;
        var leftNorm = 0d;
        var rightNorm = 0d;

        for (var index = 0; index < left.Length; index++)
        {
            dot += (double)left.Span[index] * right.Span[index];
            leftNorm += (double)left.Span[index] * left.Span[index];
            rightNorm += (double)right.Span[index] * right.Span[index];
        }

        return dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }
}
