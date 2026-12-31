using RAG.Domain.Entities;
using RAG.Domain.Exceptions;

namespace RAG.Domain.Tests;

public class ChunkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_sem_embedding_nao_e_vetorizado()
    {
        var documentId = Guid.NewGuid();

        var chunk = Chunk.Create(Guid.NewGuid(), documentId, ordinal: 0, "  texto do fragmento  ", Now);

        Assert.Equal(documentId, chunk.DocumentId);
        Assert.Equal("texto do fragmento", chunk.Text);
        Assert.False(chunk.IsVectorized);
        Assert.True(chunk.Embedding.IsEmpty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_com_texto_vazio_lança_regra_de_dominio(string text)
    {
        Assert.Throws<DomainRuleException>(() =>
            Chunk.Create(Guid.NewGuid(), Guid.NewGuid(), 0, text, Now));
    }

    [Fact]
    public void Create_com_ordinal_negativo_lança_regra_de_dominio()
    {
        Assert.Throws<DomainRuleException>(() =>
            Chunk.Create(Guid.NewGuid(), Guid.NewGuid(), -1, "texto", Now));
    }

    [Fact]
    public void WithEmbedding_vetor_valido_marca_fragmento_como_vetorizado()
    {
        var chunk = Chunk.Create(Guid.NewGuid(), Guid.NewGuid(), 0, "texto", Now);
        var embedding = new float[] { 0.1f, -0.2f, 0.3f };

        var vectorized = chunk.WithEmbedding(embedding, Now.AddSeconds(5));

        Assert.True(vectorized.IsVectorized);
        Assert.Equal(3, vectorized.Embedding.Length);
        Assert.Equal("texto", vectorized.Text);
        Assert.Equal(Now.AddSeconds(5), vectorized.UpdatedAt);
    }

    [Fact]
    public void WithEmbedding_vazio_ou_com_nan_lança_regra_de_dominio()
    {
        var chunk = Chunk.Create(Guid.NewGuid(), Guid.NewGuid(), 0, "texto", Now);

        Assert.Throws<DomainRuleException>(() => chunk.WithEmbedding(ReadOnlyMemory<float>.Empty, Now));
        Assert.Throws<DomainRuleException>(() => chunk.WithEmbedding(new float[] { 0.1f, float.NaN }, Now));
    }
}
