using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class IngestionPipelineTests
{
    [Fact]
    public async Task RunAsync_cria_documento_e_fragmentos_para_arquivo_novo()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/arquitetura.md", "# Arquitetura\n\nSQLite local com FTS5.");

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(1, report.SourcesProcessed);
        Assert.Equal(1, report.Created);
        Assert.Equal(0, report.Failed);

        var document = await fixture.DocumentStore.FindByPathAsync(
            (await fixture.SourceStore.ListAsync(fixture.Scope))[0].Id,
            "docs\\arquitetura.md",
            fixture.Scope);

        Assert.NotNull(document);
        Assert.Equal(DocumentStatus.Indexed, document.Status);
        Assert.Equal(DocumentKind.Markdown, document.Kind);
        Assert.True(document.ChunkCount >= 1);

        var chunks = await fixture.DocumentStore.GetChunksAsync(document.Id);
        Assert.Equal(document.ChunkCount, chunks.Count);
        Assert.All(chunks, chunk => Assert.Equal(document.Id, chunk.DocumentId));
    }

    [Fact]
    public async Task RunAsync_nao_reprocessa_arquivo_inalterado()
    {
        await using var fixture = await CreateFixtureAsync();
        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/notas.txt", "conteúdo estável");

        await fixture.Pipeline.RunAsync(fixture.Scope);
        fixture.Clock.Advance(TimeSpan.FromMinutes(5));

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(0, report.Created);
        Assert.Equal(0, report.Updated);
        Assert.Equal(1, report.Unchanged);

        var document = await fixture.DocumentStore.FindByPathAsync(source.Id, "docs\\notas.txt", fixture.Scope);
        Assert.NotNull(document);
        Assert.Equal(DocumentStatus.Indexed, document.Status);
        Assert.Equal("conteúdo estável", (await fixture.DocumentStore.GetChunksAsync(document.Id)).Single().Text);
    }

    [Fact]
    public async Task RunAsync_reprocessa_quando_o_conteudo_muda()
    {
        await using var fixture = await CreateFixtureAsync();
        var source = await fixture.AddAuthorizedSourceAsync();
        var path = fixture.WriteFile("docs/notas.txt", "conteúdo original");

        await fixture.Pipeline.RunAsync(fixture.Scope);

        fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        File.WriteAllText(path, "conteúdo alterado com mais informações");

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(1, report.Updated);
        Assert.Equal(0, report.Unchanged);

        var document = await fixture.DocumentStore.FindByPathAsync(source.Id, "docs\\notas.txt", fixture.Scope);
        Assert.NotNull(document);
        Assert.Equal("conteúdo alterado com mais informações", (await fixture.DocumentStore.GetChunksAsync(document.Id)).Single().Text);
    }

    [Fact]
    public async Task RunAsync_marca_como_ausente_arquivo_removido()
    {
        await using var fixture = await CreateFixtureAsync();
        var source = await fixture.AddAuthorizedSourceAsync();
        var path = fixture.WriteFile("docs/temporario.txt", "será removido");

        await fixture.Pipeline.RunAsync(fixture.Scope);

        File.Delete(path);
        fixture.Clock.Advance(TimeSpan.FromMinutes(5));

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(1, report.Missing);

        var document = await fixture.DocumentStore.FindByPathAsync(source.Id, "docs\\temporario.txt", fixture.Scope);
        Assert.NotNull(document);
        Assert.Equal(DocumentStatus.Missing, document.Status);
    }

    [Fact]
    public async Task RunAsync_registra_tipo_nao_suportado_com_motivo()
    {
        await using var fixture = await CreateFixtureAsync();
        var source = await fixture.AddAuthorizedSourceAsync();
        var path = Path.Combine(fixture.Root, "assets");
        Directory.CreateDirectory(path);
        File.WriteAllBytes(Path.Combine(path, "logo.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(1, report.Failed);
        Assert.Single(report.Failures);
        Assert.Contains("não suportado", report.Failures[0].Reason, StringComparison.OrdinalIgnoreCase);

        var document = await fixture.DocumentStore.FindByPathAsync(source.Id, Path.Combine("assets", "logo.png"), fixture.Scope);
        Assert.NotNull(document);
        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Equal(DocumentKind.Unknown, document.Kind);
    }

    [Fact]
    public async Task RunAsync_ignora_fonte_nao_autorizada()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddUnauthorizedSourceAsync();
        fixture.WriteFile("docs/secreto.md", "não deve ser indexado");

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);

        Assert.Equal(0, report.SourcesProcessed);
        Assert.Equal(0, report.Created);
        Assert.Empty(await fixture.DocumentStore.ListAsync(fixture.Scope));
    }

    [Fact]
    public async Task RunAsync_isola_documentos_por_escopo()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/projeto.md", "conteúdo do projeto");

        await fixture.Pipeline.RunAsync(fixture.Scope);

        var outroEscopo = ProjectScope.Create("OutroProjeto");
        Assert.Empty(await fixture.DocumentStore.ListAsync(outroEscopo));
        Assert.Null(await fixture.DocumentStore.FindAsync((await fixture.DocumentStore.ListAsync(fixture.Scope))[0].Id, outroEscopo));
    }

    [Fact]
    public async Task RunAsync_persiste_fragmentos_com_embeddings()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/conteudo.md", "conhecimento persistente com embeddings locais.");

        await fixture.Pipeline.RunAsync(fixture.Scope);

        var document = (await fixture.DocumentStore.ListAsync(fixture.Scope)).Single();
        var chunks = await fixture.DocumentStore.GetChunksAsync(document.Id);

        Assert.NotEmpty(chunks);
        Assert.All(chunks, chunk =>
        {
            Assert.True(chunk.IsVectorized);
            Assert.Equal(fixture.EmbeddingProvider.Dimensions, chunk.Embedding.Length);
        });
    }

    [Fact]
    public async Task RunAsync_reaproveita_embeddings_de_fragmentos_inalterados()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();

        var estavel = string.Join(' ', Enumerable.Range(0, 90).Select(index => $"term{index:D3}"));
        var caminho = fixture.WriteFile("docs/longo.txt", estavel + " final-0001");

        await fixture.Pipeline.RunAsync(fixture.Scope);

        var document = (await fixture.DocumentStore.ListAsync(fixture.Scope)).Single();
        var antes = (await fixture.DocumentStore.GetChunksAsync(document.Id)).ToDictionary(chunk => chunk.Ordinal);
        Assert.True(antes.Count >= 2);

        fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        File.WriteAllText(caminho, estavel + " final-0002-modificado");

        var report = await fixture.Pipeline.RunAsync(fixture.Scope);
        Assert.Equal(1, report.Updated);

        var depois = (await fixture.DocumentStore.GetChunksAsync(document.Id)).ToDictionary(chunk => chunk.Ordinal);

        foreach (var (ordinal, chunk) in depois.Where(entry => entry.Key < antes.Count - 1))
        {
            Assert.Equal(antes[ordinal].Embedding.ToArray(), chunk.Embedding.ToArray());
        }

        Assert.NotEqual(
            antes[antes.Count - 1].Embedding.ToArray(),
            depois[antes.Count - 1].Embedding.ToArray());
    }

    private static async Task<IngestionFixture> CreateFixtureAsync()
    {
        var fixture = new IngestionFixture();
        await fixture.InitializeAsync();
        return fixture;
    }
}
