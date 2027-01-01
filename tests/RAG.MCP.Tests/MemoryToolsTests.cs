using System.Security.Claims;
using ModelContextProtocol;
using RAG.Domain.Enums;
using RAG.MCP.Server.Tools;
using RAG.MCP.Tests.Support;

namespace RAG.MCP.Tests;

public class MemoryToolsTests
{
    [Fact]
    public async Task MemorySaveAsync_persiste_memoria_no_escopo_informado()
    {
        await using var fixture = await CreateFixtureAsync();

        var result = await fixture.MemoryTools.MemorySaveAsync(
            "O MCP_RAG usa SQLite local com FTS5.",
            fixture.Scope.Name,
            MemoryCategory.Semantic,
            Provenance.User,
            0.7,
            0.9);

        Assert.True(result.Success);
        Assert.NotNull(result.MemoryId);
        Assert.Equal(MemoryCategory.Semantic, result.Category);
        Assert.Equal(MemoryStatus.Active, result.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MemorySaveAsync_conteudo_invalido_lanca_InvalidParams(string content)
    {
        await using var fixture = await CreateFixtureAsync();

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.MemoryTools.MemorySaveAsync(content, fixture.Scope.Name));

        Assert.Equal(McpErrorCode.InvalidParams, exception.ErrorCode);
    }

    [Fact]
    public async Task MemorySaveAsync_conteudo_acima_do_limite_lanca_InvalidParams()
    {
        await using var fixture = await CreateFixtureAsync(maxContentLength: 50);

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.MemoryTools.MemorySaveAsync(new string('x', 51), fixture.Scope.Name));

        Assert.Equal(McpErrorCode.InvalidParams, exception.ErrorCode);
        Assert.Contains("limite", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task MemorySaveAsync_sem_escopo_lanca_InvalidParams(string? projectScope)
    {
        await using var fixture = await CreateFixtureAsync();

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.MemoryTools.MemorySaveAsync("conteúdo válido de memória.", projectScope!));

        Assert.Equal(McpErrorCode.InvalidParams, exception.ErrorCode);
    }

    [Fact]
    public async Task MemorySearchAsync_retorna_itens_com_proveniencia_e_escopo()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryTools.MemorySaveAsync(
            "Preferência por SQLite local com WAL.",
            fixture.Scope.Name,
            MemoryCategory.Semantic,
            Provenance.User,
            0.6,
            0.9);

        var result = await fixture.MemoryTools.MemorySearchAsync("SQLite WAL", fixture.Scope.Name);

        Assert.Single(result.Items);
        Assert.Equal(fixture.Scope.Name, result.Items[0].Scope);
        Assert.Equal(Provenance.User, result.Items[0].Provenance);
        Assert.True(result.Items[0].Score > 0d);
        Assert.Equal(1, result.Count);
    }

    [Fact]
    public async Task MemorySearchAsync_respeita_o_teto_de_resultados()
    {
        await using var fixture = await CreateFixtureAsync(maxResultsCeiling: 2);

        await fixture.MemoryTools.MemorySaveAsync("alpha beta gamma delta", fixture.Scope.Name, MemoryCategory.Semantic, Provenance.User, 0.5, 0.9);
        await fixture.MemoryTools.MemorySaveAsync("alpha beta epsilon zeta", fixture.Scope.Name, MemoryCategory.Semantic, Provenance.User, 0.5, 0.9);
        await fixture.MemoryTools.MemorySaveAsync("alpha beta eta theta", fixture.Scope.Name, MemoryCategory.Semantic, Provenance.User, 0.5, 0.9);

        var result = await fixture.MemoryTools.MemorySearchAsync("alpha beta", fixture.Scope.Name, maxResults: 50);

        Assert.True(result.Items.Count <= 2);
    }

    [Fact]
    public async Task MemoryRetrieveAsync_memoria_inexistente_lanca_ResourceNotFound()
    {
        await using var fixture = await CreateFixtureAsync();

        var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
            fixture.MemoryTools.MemoryRetrieveAsync(Guid.NewGuid(), fixture.Scope.Name));

        Assert.Equal(McpErrorCode.ResourceNotFound, exception.ErrorCode);
    }

    [Fact]
    public async Task MemoryUpdateAsync_atualiza_e_devolve_a_nova_versao()
    {
        await using var fixture = await CreateFixtureAsync();

        var saved = await fixture.MemoryTools.MemorySaveAsync(
            "Conteúdo original.",
            fixture.Scope.Name,
            MemoryCategory.Semantic,
            Provenance.User,
            0.5,
            0.9);

        var updated = await fixture.MemoryTools.MemoryUpdateAsync(
            saved.MemoryId!.Value,
            fixture.Scope.Name,
            "Conteúdo corrigido.",
            0.95,
            "correção informada");

        Assert.True(updated.Success);
        Assert.Equal(2, updated.Version);
    }

    [Fact]
    public async Task MemoryForgetAsync_marca_memoria_como_descartada()
    {
        await using var fixture = await CreateFixtureAsync();

        var saved = await fixture.MemoryTools.MemorySaveAsync(
            "Memória a ser esquecida.",
            fixture.Scope.Name,
            MemoryCategory.Episodic,
            Provenance.User,
            0.5,
            0.9);

        var forgotten = await fixture.MemoryTools.MemoryForgetAsync(saved.MemoryId!.Value, fixture.Scope.Name, "solicitação");

        Assert.True(forgotten.Success);

        var memory = await fixture.MemoryStore.FindAsync(saved.MemoryId!.Value, fixture.Scope);
        Assert.NotNull(memory);
        Assert.Equal(MemoryStatus.Discarded, memory.Status);
    }

    [Fact]
    public async Task MemoryContextAsync_retorna_memorias_e_documentos_do_escopo()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/contexto.md", "contexto do projeto MCP_RAG.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        await fixture.MemoryTools.MemorySaveAsync(
            "Fase 6 concluída com testes.",
            fixture.Scope.Name,
            MemoryCategory.Contextual,
            Provenance.User,
            0.6,
            0.9);

        var result = await fixture.MemoryTools.MemoryContextAsync(fixture.Scope.Name);

        Assert.Single(result.Memories);
        Assert.Single(result.Documents);
        Assert.Equal("docs\\contexto.md", result.Documents[0].Path);
    }

    [Fact]
    public async Task MemorySaveAsync_com_identidade_autenticada_sem_escopo_lanca_AcessoNegado()
    {
        await using var fixture = await CreateFixtureAsync(authorizer: new DelegateScopeAuthorizer(allowed: false));

        SetPrincipal("harness-externo", scopes: new[] { "outro-escopo" }, permissions: new[] { "memory:write" });
        try
        {
            var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
                fixture.MemoryTools.MemorySaveAsync("conteúdo válido de memória.", fixture.Scope.Name));

            Assert.Equal(McpErrorCode.InvalidRequest, exception.ErrorCode);
            Assert.Empty(await fixture.MemoryStore.QueryAsync(new Domain.Contracts.MemoryQuery { Scope = fixture.Scope, MaxResults = 10 }));
        }
        finally
        {
            McpRequestIdentity.Set(null);
        }
    }

    [Fact]
    public async Task MemorySearchAsync_com_identidade_autenticada_sem_escopo_nao_divulga_conteudo()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryTools.MemorySaveAsync(
            "conteúdo sensível do projeto.",
            fixture.Scope.Name,
            MemoryCategory.Semantic,
            Provenance.User,
            0.6,
            0.9);

        var denying = new DelegateScopeAuthorizer(allowed: false);
        var tools = new MemoryTools(
            fixture.SaveMemory,
            fixture.UpdateMemory,
            fixture.ForgetMemory,
            fixture.MemoryStore,
            fixture.Retrieval,
            fixture.DocumentStore,
            denying,
            fixture.Options);

        SetPrincipal("harness-externo", scopes: new[] { "outro-escopo" }, permissions: new[] { "memory:read" });
        try
        {
            var exception = await Assert.ThrowsAsync<McpProtocolException>(() =>
                tools.MemorySearchAsync("conteúdo sensível", fixture.Scope.Name));

            Assert.Equal(McpErrorCode.InvalidRequest, exception.ErrorCode);
        }
        finally
        {
            McpRequestIdentity.Set(null);
        }
    }

    private static void SetPrincipal(string identity, IEnumerable<string> scopes, IEnumerable<string> permissions)
    {
        var claims = new List<Claim> { new("identity", identity), new(ClaimTypes.Name, identity) };
        claims.AddRange(scopes.Select(s => new Claim("scope", s)));
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));
        McpRequestIdentity.Set(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")));
    }

    private static async Task<McpToolFixture> CreateFixtureAsync(int maxResultsCeiling = 50, int maxContentLength = 20_000, Domain.Contracts.IScopeAuthorizer? authorizer = null)
    {
        var fixture = new McpToolFixture(maxResultsCeiling, maxContentLength, authorizer);
        await fixture.InitializeAsync();
        return fixture;
    }
}
