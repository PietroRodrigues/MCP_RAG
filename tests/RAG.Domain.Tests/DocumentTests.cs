using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.Exceptions;

namespace RAG.Domain.Tests;

public class DocumentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_inicia_pendente_com_hash_e_sem_fragmentos()
    {
        var document = Document.Create(Guid.NewGuid(), Guid.NewGuid(), "Docs/arquivo.md", DocumentKind.Markdown, "abc123", Now);

        Assert.Equal(DocumentStatus.Pending, document.Status);
        Assert.Equal(0, document.ChunkCount);
        Assert.Equal("abc123", document.ContentHash);
        Assert.Null(document.FailureReason);
    }

    [Theory]
    [InlineData("/tmp/doc.md")]
    [InlineData("")]
    [InlineData("../secreto.md")]
    [InlineData("Docs/../../secreto.md")]
    public void Create_com_caminho_fora_da_raiz_lança_regra_de_dominio(string path)
    {
        var sourceId = Guid.NewGuid();

        Assert.Throws<DomainRuleException>(() =>
            Document.Create(Guid.NewGuid(), sourceId, path, DocumentKind.PlainText, "abc123", Now));
    }

    [Fact]
    public void Create_com_hash_vazio_lança_regra_de_dominio()
    {
        Assert.Throws<DomainRuleException>(() =>
            Document.Create(Guid.NewGuid(), Guid.NewGuid(), "Docs/arquivo.md", DocumentKind.Markdown, "   ", Now));
    }

    [Fact]
    public void MarkIndexed_registra_quantidade_de_fragmentos()
    {
        var document = Document.Create(Guid.NewGuid(), Guid.NewGuid(), "Docs/arquivo.md", DocumentKind.Markdown, "abc123", Now);

        var indexed = document.MarkIndexed(4, Now.AddMinutes(1));

        Assert.Equal(DocumentStatus.Indexed, indexed.Status);
        Assert.Equal(4, indexed.ChunkCount);
        Assert.Null(indexed.FailureReason);
        Assert.Equal(Now.AddMinutes(1), indexed.UpdatedAt);
    }

    [Fact]
    public void MarkMissing_e_MarkFailed_registram_situacoes_distintas()
    {
        var document = Document.Create(Guid.NewGuid(), Guid.NewGuid(), "Docs/arquivo.md", DocumentKind.Markdown, "abc123", Now)
            .MarkIndexed(2, Now.AddMinutes(1));

        var missing = document.MarkMissing(Now.AddMinutes(2));
        var failed = document.MarkFailed("arquivo ilegível", Now.AddMinutes(3));

        Assert.Equal(DocumentStatus.Missing, missing.Status);
        Assert.Equal(2, missing.ChunkCount);
        Assert.Equal(DocumentStatus.Failed, failed.Status);
        Assert.Equal("arquivo ilegível", failed.FailureReason);
    }

    [Fact]
    public void MarkFailed_sem_motivo_lança_regra_de_dominio()
    {
        var document = Document.Create(Guid.NewGuid(), Guid.NewGuid(), "Docs/arquivo.md", DocumentKind.Markdown, "abc123", Now);

        Assert.Throws<DomainRuleException>(() => document.MarkFailed("   ", Now));
    }
}
