using RAG.Memory;

namespace RAG.Application.Tests;

public class TextSimilarityTests
{
    [Fact]
    public void Jaccard_textos_iguais_retorna_um() =>
        Assert.Equal(1d, TextSimilarity.Jaccard("arquitetura usa sqlite", "arquitetura usa sqlite"));

    [Fact]
    public void Jaccard_textos_distintos_retorna_zero() =>
        Assert.Equal(0d, TextSimilarity.Jaccard("alpha beta", "gamma delta"));

    [Fact]
    public void Jaccard_ignora_caixa_e_pontuacao() =>
        Assert.Equal(1d, TextSimilarity.Jaccard("SQLite, Local!", "sqlite local"));

    [Fact]
    public void Jaccard_partial_retorna_proporcao_esperada()
    {
        // Interseção 7 (a..g), união 9.
        var similarity = TextSimilarity.Jaccard("a b c d e f g h", "a b c d e f g i");

        Assert.Equal(7d / 9d, similarity, precision: 6);
    }

    [Fact]
    public void Jaccard_textos_vazios_sao_considerados_iguais() =>
        Assert.Equal(1d, TextSimilarity.Jaccard("   ", " ... "));
}
