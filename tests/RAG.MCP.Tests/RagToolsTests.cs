using ModelContextProtocol;
using RAG.MCP.Tests.Support;

namespace RAG.MCP.Tests;

public class RagToolsTests
{
    [Fact]
    public async Task RagSearchAsync_encontra_fragmento_indexado()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/arquitetura.md", "A arquitetura usa SQLite local com FTS5.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var result = await fixture.RagTools.RagSearchAsync("arquitetura SQLite", fixture.Scope.Name);

        Assert.NotEmpty(result.Items);
        Assert.Equal(fixture.Scope.Name, result.Scope);
        Assert.All(result.Items, item => Assert.False(string.IsNullOrWhiteSpace(item.SourcePath)));
        Assert.All(result.Items, item => Assert.True(item.Score > 0d));
    }

    [Fact]
    public async Task RagSearchAsync_nao_devolve_fragmentos_de_outro_escopo()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/secreto.md", "conteúdo sensível do projeto principal.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var result = await fixture.RagTools.RagSearchAsync("conteúdo sensível", "OutroProjeto");

        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task RagGetSourceAsync_devolve_fragmentos_com_rastreabilidade()
    {
        await using var fixture = await CreateFixtureAsync();
        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/conteudo.md", "conhecimento persistente com fragmentação.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var document = (await fixture.DocumentStore.ListAsync(fixture.Scope)).Single();

        var result = await fixture.RagTools.RagGetSourceAsync(document.Id, fixture.Scope.Name);

        Assert.Equal(document.Path, result.Path);
        Assert.Equal(source.Id, document.SourceId);
        Assert.NotEmpty(result.Chunks);
        Assert.All(result.Chunks, chunk => Assert.Equal(document.Id, chunk.DocumentId));
    }

    [Fact]
    public async Task RagGetSourceAsync_documento_inexistente_lança_ResourceNotFound()
    {
        await using var fixture = await CreateFixtureAsync();

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.RagTools.RagGetSourceAsync(Guid.NewGuid(), fixture.Scope.Name));

        Assert.Equal(McpErrorCode.ResourceNotFound, exception.ErrorCode);
    }

    [Fact]
    public async Task RagSearchAsync_consulta_vazia_lança_InvalidParams()
    {
        await using var fixture = await CreateFixtureAsync();

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.RagTools.RagSearchAsync("   ", fixture.Scope.Name));

        Assert.Equal(McpErrorCode.InvalidParams, exception.ErrorCode);
    }

    private static async Task<McpToolFixture> CreateFixtureAsync()
    {
        var fixture = new McpToolFixture();
        await fixture.InitializeAsync();
        return fixture;
    }
}
