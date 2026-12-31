using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.Integration.Tests;

public class SqliteRetrievalStoreTests
{
    [Fact]
    public async Task SearchChunksAsync_encontra_fragmento_pelo_termo_lexical()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/arquitetura.md", "A arquitetura usa SQLite local com FTS5 para busca lexical.");

        await fixture.Ingestion.RunAsync(fixture.Scope);

        var results = await fixture.Retrieval.SearchChunksAsync(new RetrievalQuery
        {
            Text = "arquitetura",
            Scope = fixture.Scope,
            MaxResults = 10,
        });

        Assert.NotEmpty(results);
        Assert.Contains(results, result => result.Text.Contains("SQLite", StringComparison.Ordinal));
        Assert.All(results, result => Assert.True(result.Score > 0d));
        Assert.All(results, result => Assert.NotEqual(Guid.Empty, result.DocumentId));
        Assert.All(results, result => Assert.False(string.IsNullOrWhiteSpace(result.SourcePath)));
    }

    [Fact]
    public async Task SearchChunksAsync_retorna_vazio_quando_nenhum_termo_corresponde()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/conteudo.md", "conhecimento sobre fragmentação e embeddings.");

        await fixture.Ingestion.RunAsync(fixture.Scope);

        var results = await fixture.Retrieval.SearchChunksAsync(new RetrievalQuery
        {
            Text = "zzzznaoexistente",
            Scope = fixture.Scope,
            MaxResults = 10,
        });

        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchChunksAsync_respeita_o_teto_rigido_de_resultados()
    {
        await using var fixture = await CreateFixtureAsync(maxResultsCeiling: 2);
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/um.md", "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi.");
        fixture.WriteFile("docs/dois.md", "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi.");
        fixture.WriteFile("docs/tres.md", "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi.");

        await fixture.Ingestion.RunAsync(fixture.Scope);

        var results = await fixture.Retrieval.SearchChunksAsync(new RetrievalQuery
        {
            Text = "alpha beta gamma",
            Scope = fixture.Scope,
            MaxResults = 50,
        });

        Assert.NotEmpty(results);
        Assert.True(results.Count <= 2);
    }

    [Fact]
    public async Task SearchChunksAsync_isola_fragmentos_de_outro_escopo()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/privado.md", "conteúdo secreto do projeto principal.");

        await fixture.Ingestion.RunAsync(fixture.Scope);

        var outroEscopo = ProjectScope.Create("OutroProjeto");

        var results = await fixture.Retrieval.SearchChunksAsync(new RetrievalQuery
        {
            Text = "conteúdo secreto",
            Scope = outroEscopo,
            MaxResults = 10,
        });

        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchMemoriesAsync_encontra_memoria_e_aplica_filtros()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryStore.AddAsync(
            MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Preferência por SQLite local.", fixture.Scope, Provenance.User, 0.9, 0.6, fixture.Clock.UtcNow, MemoryStatus.Active),
            "usuario");

        await fixture.MemoryStore.AddAsync(
            MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Procedural, "Processo de revisão de código.", fixture.Scope, Provenance.User, 0.4, 0.5, fixture.Clock.UtcNow, MemoryStatus.Active),
            "usuario");

        var Todas = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "SQLite",
            Scope = fixture.Scope,
            MaxResults = 10,
        });

        Assert.Single(Todas);

        var porCategoria = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "SQLite",
            Scope = fixture.Scope,
            Category = MemoryCategory.Procedural,
            MaxResults = 10,
        });

        Assert.Empty(porCategoria);

        var porConfianca = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "SQLite",
            Scope = fixture.Scope,
            MinConfidence = 0.95,
            MaxResults = 10,
        });

        Assert.Empty(porConfianca);
    }

    [Fact]
    public async Task SearchMemoriesAsync_exclui_memorias_descartadas_por_padrao()
    {
        await using var fixture = await CreateFixtureAsync();

        var memory = MemoryEntity.Create(
            Guid.NewGuid(),
            MemoryCategory.Episodic,
            "Decisão de usar SQLite local.",
            fixture.Scope,
            Provenance.User,
            0.8,
            0.5,
            fixture.Clock.UtcNow,
            MemoryStatus.Active);

        await fixture.MemoryStore.AddAsync(memory, "usuario");
        await fixture.MemoryStore.RemoveAsync(memory.Id, fixture.Scope, "usuario", "solicitação");

        var visiveis = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "SQLite",
            Scope = fixture.Scope,
            MaxResults = 10,
        });

        Assert.Empty(visiveis);

        var descartadas = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "SQLite",
            Scope = fixture.Scope,
            Status = MemoryStatus.Discarded,
            MaxResults = 10,
        });

        Assert.Single(descartadas);
    }

    [Fact]
    public async Task SearchMemoriesAsync_isola_memorias_de_outro_escopo()
    {
        await using var fixture = await CreateFixtureAsync();

        await fixture.MemoryStore.AddAsync(
            MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Segredo do projeto principal.", fixture.Scope, Provenance.User, 0.9, 0.5, fixture.Clock.UtcNow, MemoryStatus.Active),
            "usuario");

        var results = await fixture.Retrieval.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = "segredo",
            Scope = ProjectScope.Create("OutroProjeto"),
            MaxResults = 10,
        });

        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchChunksAsync_sem_termos_nao_produce_recall()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/conteudo.md", "conhecimento persistente em SQLite local.");

        await fixture.Ingestion.RunAsync(fixture.Scope);

        var results = await fixture.Retrieval.SearchChunksAsync(new RetrievalQuery
        {
            Text = "   ",
            Scope = fixture.Scope,
            MaxResults = 10,
        });

        // Consulta sem tokens não gera sinal lexical nem semântico: resultado vazio é o comportamento esperado.
        Assert.Empty(results);
    }

    private static async Task<RetrievalFixture> CreateFixtureAsync(int maxResultsCeiling = 50)
    {
        var fixture = new RetrievalFixture(maxResultsCeiling);
        await fixture.InitializeAsync();
        return fixture;
    }
}
