using ModelContextProtocol;
using RAG.Domain.Enums;
using RAG.MCP.Server.Tools;
using RAG.MCP.Tests.Support;

namespace RAG.MCP.Tests;

/// <summary>
/// Garante que a recuperação respeita o estado da fonte e do documento (seção 11 do PENDENCIAS_E_CLI):
/// fontes revogadas e documentos não indexados não podem fornecer resultados.
/// </summary>
public class RagSourceStateTests
{
    [Fact]
    public async Task RagSearch_fonte_revogada_nao_retorna_resultados()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/revogada.md", "conteúdo exclusivo da fonte revogada XYZPLM.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var antes = await fixture.RagTools.RagSearchAsync("conteúdo exclusivo revogada XYZPLM", fixture.Scope.Name);
        Assert.Single(antes.Items);

        var revogada = source.Revoke();
        await fixture.SourceStore.UpdateAsync(revogada);

        var depois = await fixture.RagTools.RagSearchAsync("conteúdo exclusivo revogada XYZPLM", fixture.Scope.Name);
        Assert.Empty(depois.Items);
    }

    [Fact]
    public async Task RagSearch_documento_removido_nao_retorna_resultados()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/removido.md", "conteúdo do documento removido QWZXPL.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var antes = await fixture.RagTools.RagSearchAsync("conteúdo documento removido QWZXPL", fixture.Scope.Name);
        Assert.Single(antes.Items);

        var document = (await fixture.DocumentStore.ListAsync(fixture.Scope))
            .Single(d => d.Path.Replace('\\', '/').EndsWith("removido.md", StringComparison.Ordinal));
        Assert.NotNull(document);
        await fixture.DocumentStore.UpdateAsync(document.MarkMissing(fixture.Clock.UtcNow));

        var depois = await fixture.RagTools.RagSearchAsync("conteúdo documento removido QWZXPL", fixture.Scope.Name);
        Assert.Empty(depois.Items);
    }

    [Fact]
    public async Task RagGetSource_documento_removido_lanca_ResourceNotFound()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/fonte.md", "conteúdo para consulta direta MNKLOP.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var document = (await fixture.DocumentStore.ListAsync(fixture.Scope))
            .Single(d => d.Path.Replace('\\', '/').EndsWith("fonte.md", StringComparison.Ordinal));
        Assert.NotNull(document);

        // Antes da remoção, a fonte é acessível.
        var ok = await fixture.RagTools.RagGetSourceAsync(document!.Id, fixture.Scope.Name);
        Assert.Equal(document.Id, ok.DocumentId);

        await fixture.DocumentStore.UpdateAsync(document.MarkMissing(fixture.Clock.UtcNow));

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.RagTools.RagGetSourceAsync(document.Id, fixture.Scope.Name));

        Assert.Equal(McpErrorCode.ResourceNotFound, exception.ErrorCode);
    }

    [Fact]
    public async Task RagSearch_fonte_autorizada_continua_retornando_apos_correcao()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/ativo.md", "documento ativo permanece recuperável RETQWZ.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var resultado = await fixture.RagTools.RagSearchAsync("documento ativo recuperável RETQWZ", fixture.Scope.Name);
        Assert.Single(resultado.Items);
    }
}
