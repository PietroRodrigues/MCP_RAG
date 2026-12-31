using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;
using RAG.Memory;

namespace RAG.Integration.Tests;

public class MemoryPipelineTests
{
    [Fact]
    public async Task ProcessAsync_conteudo_curto_e_rejeitado_pelo_ruido()
    {
        await using var fixture = await CreateFixtureAsync();

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("ok", null, Provenance.User, 0.5, 0.9, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Rejected, outcome.Result);
        Assert.Null(outcome.MemoryId);
        Assert.Contains("tamanho mínimo", outcome.Reason, StringComparison.Ordinal);
        Assert.Empty(await fixture.MemoryStore.QueryAsync(new Domain.Contracts.MemoryQuery { Scope = fixture.Scope, MaxResults = 10 }));
    }

    [Fact]
    public async Task ProcessAsync_com_rotulo_explicito_e_confianca_alta_vira_memoria_vigente()
    {
        await using var fixture = await CreateFixtureAsync();

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("O projeto MCP_RAG usa SQLite local.", MemoryCategory.Contextual, Provenance.User, 0.7, 0.95, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Persisted, outcome.Result);
        Assert.Equal(MemoryCategory.Contextual, outcome.Category);

        var memory = await fixture.MemoryStore.FindAsync(outcome.MemoryId!.Value, fixture.Scope);

        Assert.NotNull(memory);
        Assert.Equal(MemoryStatus.Active, memory.Status);
        Assert.Equal(0.95, memory.Confidence);
        Assert.Equal(1, memory.Version);
    }

    [Fact]
    public async Task ProcessAsync_sem_rotulo_classifica_por_heuristica()
    {
        await using var fixture = await CreateFixtureAsync();

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("Decidimos migrar a persistência para SQLite local.", null, Provenance.User, 0.6, null, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Persisted, outcome.Result);
        Assert.Equal(MemoryCategory.Episodic, outcome.Category);

        var memory = await fixture.MemoryStore.FindAsync(outcome.MemoryId!.Value, fixture.Scope);

        Assert.NotNull(memory);
        Assert.Equal(0.6, memory.Confidence); // confiança inferida por heurística
    }

    [Fact]
    public async Task ProcessAsync_com_confianca_baixa_envia_para_revisão()
    {
        await using var fixture = await CreateFixtureAsync();

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("Possivelmente o projeto usa alguma coisa.", MemoryCategory.Semantic, Provenance.Agent, 0.4, 0.3, "agente"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.PendingReview, outcome.Result);

        var memory = await fixture.MemoryStore.FindAsync(outcome.MemoryId!.Value, fixture.Scope);

        Assert.NotNull(memory);
        Assert.Equal(MemoryStatus.PendingReview, memory.Status);
    }

    [Fact]
    public async Task ProcessAsync_duplicata_com_maior_confianca_atualiza_a_memoria_vigente()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryStore.AddAsync(
            MemoryEntityFixture.Create("O pipeline de ingestão usa hashing determinístico.", MemoryCategory.Semantic, 0.5),
            "usuario");

        fixture.Clock.Advance(TimeSpan.FromMinutes(10));

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("O pipeline de ingestão usa hashing determinístico.", MemoryCategory.Semantic, Provenance.User, 0.6, 0.95, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Updated, outcome.Result);

        var memories = await fixture.MemoryStore.QueryAsync(new Domain.Contracts.MemoryQuery { Scope = fixture.Scope, MaxResults = 10 });
        var memory = Assert.Single(memories);

        Assert.Equal(2, memory.Version);
        Assert.Equal(0.95, memory.Confidence);

        var versions = await fixture.MemoryStore.GetVersionsAsync(memory.Id);
        Assert.Equal(2, versions.Count);
    }

    [Fact]
    public async Task ProcessAsync_duplicata_com_confianca_menor_nao_cria_novo_registro()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryStore.AddAsync(
            MemoryEntityFixture.Create("Preferência documentada de trabalho com SQLite local.", MemoryCategory.Procedural, 0.95),
            "usuario");

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("Preferência documentada de trabalho com SQLite local.", MemoryCategory.Procedural, Provenance.User, 0.5, 0.6, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Consolidated, outcome.Result);

        var memories = await fixture.MemoryStore.QueryAsync(new Domain.Contracts.MemoryQuery { Scope = fixture.Scope, MaxResults = 10 });
        Assert.Single(memories);
    }

    [Fact]
    public async Task ProcessAsync_conteudo_relacionado_registra_vinculo_e_revisão()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryStore.AddAsync(
            MemoryEntityFixture.Create("alpha beta gamma delta epsilon zeta eta theta", MemoryCategory.Semantic, 0.9),
            "usuario");

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("alpha beta gamma delta epsilon zeta eta iota", MemoryCategory.Semantic, Provenance.User, 0.5, 0.8, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.PendingReview, outcome.Result);

        var links = await fixture.MemoryStore.GetLinksAsync(outcome.MemoryId!.Value, fixture.Scope);

        Assert.Single(links);
        Assert.Equal(MemoryLinkKind.Related, links[0].Kind);
    }

    [Fact]
    public async Task ProcessAsync_nao_considera_memorias_de_outro_escopo()
    {
        await using var fixture = await CreateFixtureAsync();

        var outroEscopo = ProjectScope.Create("OutroProjeto");

        await fixture.MemoryStore.AddAsync(
            MemoryEntityFixture.Create("conhecimento sensível de outro projeto qualquer", MemoryCategory.Semantic, 0.95, outroEscopo),
            "usuario");

        var outcome = await fixture.Pipeline.ProcessAsync(
            new MemoryDraft("conhecimento sensível de outro projeto qualquer", MemoryCategory.Semantic, Provenance.User, 0.5, 0.8, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Persisted, outcome.Result);
    }

    private static async Task<MemoryEvolutionFixture> CreateFixtureAsync()
    {
        var fixture = new MemoryEvolutionFixture();
        await fixture.InitializeAsync();
        return fixture;
    }
}

/// <summary>Atalho para criação de memórias nos testes de pipeline.</summary>
internal static class MemoryEntityFixture
{
    public static Domain.Entities.Memory Create(
        string content,
        MemoryCategory category,
        double confidence,
        ProjectScope? scope = null) =>
        Domain.Entities.Memory.Create(
            Guid.NewGuid(),
            category,
            content,
            scope ?? ProjectScope.Create("MCP_RAG"),
            Provenance.User,
            confidence,
            0.5,
            DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00"),
            MemoryStatus.Active);
}
