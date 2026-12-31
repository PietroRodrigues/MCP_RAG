using RAG.Ingestion;

namespace RAG.Ingestion.Tests;

public class TextNormalizerTests
{
    [Fact]
    public void Normalize_unifica_quebras_de_linha_e_remove_controle()
    {
        var normalized = TextNormalizer.Normalize("linha um\r\nlinha dois\r\nlinha três\0");

        Assert.Equal("linha um\nlinha dois\nlinha três", normalized);
    }

    [Fact]
    public void Normalize_colapsa_linhas_em_branco_excessivas()
    {
        var normalized = TextNormalizer.Normalize("a\n\n\n\n\nb");

        Assert.Equal("a\n\nb", normalized);
    }

    [Fact]
    public void Normalize_remove_espacos_finais_e_conserva_tabs_internos()
    {
        var normalized = TextNormalizer.Normalize("coluna1\tcoluna2   \n");

        Assert.Equal("coluna1\tcoluna2", normalized);
    }
}
