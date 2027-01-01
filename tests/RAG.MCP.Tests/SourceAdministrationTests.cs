using RAG.Application.UseCases;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;
using RAG.MCP.Tests.Support;

namespace RAG.MCP.Tests;

/// <summary>
/// Administração local de fontes (doc, seção 12): registro, revogação, listagem e remoção.
/// Usa stores e pipeline reais (SQLite) — nenhuma tool MCP expõe administração.
/// </summary>
public class SourceAdministrationTests
{
    [Fact]
    public async Task AddSource_registra_fonte_autorizada_e_permite_ingestao_e_consulta()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var useCase = new AddSourceUseCase(fixture.SourceStore, fixture.Clock);
        var root = CreateTemporaryDirectory(out var cleanup);
        try
        {
            File.WriteAllText(Path.Combine(root, "admin.md"), "conteúdo administrado pela fonte local ADMQZX.");

            var result = await useCase.ExecuteAsync(root, fixture.Scope);

            Assert.False(result.RootWasSymbolicLink);
            Assert.Equal(Path.GetFullPath(root), result.ResolvedRootPath);

            await fixture.Ingestion.RunAsync(fixture.Scope);
            var search = await fixture.RagTools.RagSearchAsync("conteúdo administrado ADMQZX", fixture.Scope.Name);
            Assert.Single(search.Items);
        }
        finally
        {
            cleanup();
        }
    }

    [Fact]
    public async Task AddSource_caminho_inexistente_lanca_DomainRuleException()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var useCase = new AddSourceUseCase(fixture.SourceStore, fixture.Clock);
        var inexistente = Path.Combine(Path.GetTempPath(), "rag-inexistente-" + Guid.NewGuid().ToString("N"));

        var exception = await Assert.ThrowsAsync<DomainRuleException>(() =>
            useCase.ExecuteAsync(inexistente, fixture.Scope));

        Assert.Contains("não existe", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AddSource_caminho_relativo_lanca_DomainRuleException()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var useCase = new AddSourceUseCase(fixture.SourceStore, fixture.Clock);

        var exception = await Assert.ThrowsAsync<DomainRuleException>(() =>
            useCase.ExecuteAsync("pasta/relativa", fixture.Scope));

        Assert.Contains("absoluto", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RevokeSource_bloqueia_ingestao_e_consulta_e_permite_relistagem()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/revogada.md", "conteúdo a ser revogado VBNTYU.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        var antes = await fixture.RagTools.RagSearchAsync("conteúdo revogado VBNTYU", fixture.Scope.Name);
        Assert.Single(antes.Items);

        var useCase = new RevokeSourceUseCase(fixture.SourceStore);
        Assert.True(await useCase.ExecuteAsync(source.Id, fixture.Scope));
        // Idempotente: fonte já revogada continua encontrada; revoke repete sem efeito adverso.
        Assert.True(await useCase.ExecuteAsync(source.Id, fixture.Scope));

        var listagem = await new ListSourcesUseCase(fixture.SourceStore).ExecuteAsync(fixture.Scope);
        var revogada = Assert.Single(listagem);
        Assert.False(revogada.IsAuthorized);

        var depois = await fixture.RagTools.RagSearchAsync("conteúdo revogado VBNTYU", fixture.Scope.Name);
        Assert.Empty(depois.Items);
    }

    [Fact]
    public async Task RemoveSource_remove_da_listagem_e_da_consulta()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var useCase = new AddSourceUseCase(fixture.SourceStore, fixture.Clock);
        var root = CreateTemporaryDirectory(out var cleanup);
        try
        {
            File.WriteAllText(Path.Combine(root, "removivel.md"), "conteúdo de fonte removível PLOKMN.");
            var added = await useCase.ExecuteAsync(root, fixture.Scope);

            await fixture.Ingestion.RunAsync(fixture.Scope);
            var antes = await fixture.RagTools.RagSearchAsync("conteúdo removível PLOKMN", fixture.Scope.Name);
            Assert.Single(antes.Items);

            Assert.True(await new RemoveSourceUseCase(fixture.SourceStore).ExecuteAsync(added.SourceId, fixture.Scope));
            Assert.False(await new RemoveSourceUseCase(fixture.SourceStore).ExecuteAsync(added.SourceId, fixture.Scope));

            var listagem = await new ListSourcesUseCase(fixture.SourceStore).ExecuteAsync(fixture.Scope);
            Assert.Empty(listagem);

            var depois = await fixture.RagTools.RagSearchAsync("conteúdo removível PLOKMN", fixture.Scope.Name);
            Assert.Empty(depois.Items);
        }
        finally
        {
            cleanup();
        }
    }

    private static string CreateTemporaryDirectory(out Action cleanup)
    {
        var root = Path.Combine(Path.GetTempPath(), "rag-admin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        cleanup = () =>
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Diretório pode estar em uso por um instante; não falha o teste.
            }
        };
        return root;
    }
}
