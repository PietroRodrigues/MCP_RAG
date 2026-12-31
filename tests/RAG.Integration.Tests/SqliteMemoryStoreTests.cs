using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.Integration.Tests;

public class SqliteMemoryStoreTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-31T09:00:00.0000000+00:00");
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public async Task AddAsync_persiste_memoria_e_registra_primeira_versao()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(
            Guid.NewGuid(),
            MemoryCategory.Semantic,
            "Preferência de trabalho documentada.",
            Scope,
            Provenance.User,
            0.9,
            0.6,
            Now,
            MemoryStatus.Active);

        await fixture.Store.AddAsync(memory, "usuario");

        var found = await fixture.Store.FindAsync(memory.Id, Scope);

        Assert.NotNull(found);
        Assert.Equal(memory.Content, found.Content);
        Assert.Equal(MemoryStatus.Active, found.Status);
        Assert.Equal(Provenance.User, found.Provenance);
        Assert.Equal(1, found.Version);
        Assert.Equal(Now, found.CreatedAt);

        var versions = await fixture.Store.GetVersionsAsync(memory.Id);
        Assert.Single(versions);
        Assert.Equal("usuario", versions[0].Actor);
        Assert.Equal(1, versions[0].Version);
    }

    [Fact]
    public async Task FindAsync_com_escopo_diferente_nao_encontra_memoria()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Conteúdo.", Scope, Provenance.User, 0.8, 0.5, Now, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "usuario");

        var otherScope = ProjectScope.Create("OutroProjeto");

        Assert.Null(await fixture.Store.FindAsync(memory.Id, otherScope));
        Assert.Empty(await fixture.Store.QueryAsync(new MemoryQuery { Scope = otherScope, MaxResults = 10 }));
    }

    [Fact]
    public async Task QueryAsync_aplica_filtros_de_categoria_confianca_e_limite()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        await fixture.Store.AddAsync(MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Fato A.", Scope, Provenance.User, 0.9, 0.5, Now, MemoryStatus.Active), "usuario");
        await fixture.Store.AddAsync(MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Procedural, "Processo B.", Scope, Provenance.User, 0.4, 0.5, Now, MemoryStatus.Active), "usuario");
        await fixture.Store.AddAsync(MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Procedural, "Processo C.", Scope, Provenance.User, 0.7, 0.5, Now, MemoryStatus.Active), "usuario");

        var semantic = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, Category = MemoryCategory.Semantic, MaxResults = 10 });
        Assert.Single(semantic);

        var procedural = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, Category = MemoryCategory.Procedural, MaxResults = 10 });
        Assert.Equal(2, procedural.Count);

        var confiantes = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, MinConfidence = 0.5, MaxResults = 10 });
        Assert.Equal(2, confiantes.Count);

        var limitados = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, MaxResults = 1 });
        Assert.Single(limitados);
    }

    [Fact]
    public async Task QueryAsync_exclui_descartadas_por_padrao_e_as_retorna_quando_solicitadas()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Episodic, "Evento.", Scope, Provenance.User, 0.8, 0.5, Now, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "usuario");
        await fixture.Store.RemoveAsync(memory.Id, Scope, "usuario", "solicitação");

        var visiveis = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, MaxResults = 10 });
        Assert.Empty(visiveis);

        var descartadas = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, Status = MemoryStatus.Discarded, MaxResults = 10 });
        Assert.Single(descartadas);
        Assert.Equal(MemoryStatus.Discarded, descartadas[0].Status);
    }

    [Fact]
    public async Task UpdateAsync_incrementa_versao_e_registra_historico_na_mesma_transacao()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Contextual, "Fase 3 concluída.", Scope, Provenance.User, 0.7, 0.5, Now, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "usuario");

        var updated = memory.UpdateContent("Fase 4 concluída.", 0.95, Now.AddHours(1));
        await fixture.Store.UpdateAsync(updated, "usuario", "correção de conteúdo");

        var found = await fixture.Store.FindAsync(memory.Id, Scope);

        Assert.NotNull(found);
        Assert.Equal("Fase 4 concluída.", found.Content);
        Assert.Equal(2, found.Version);
        Assert.Equal(0.95, found.Confidence);
        Assert.Equal(Now.AddHours(1), found.UpdatedAt);

        var versions = await fixture.Store.GetVersionsAsync(memory.Id);
        Assert.Equal(2, versions.Count);
        Assert.Equal("Fase 3 concluída.", versions[0].Content);
        Assert.Equal("Fase 4 concluída.", versions[1].Content);
        Assert.Equal("correção de conteúdo", versions[1].Reason);
    }

    [Fact]
    public async Task UpdateAsync_em_escopo_diferente_lanca_regra_de_dominio()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Conteúdo.", Scope, Provenance.User, 0.8, 0.5, Now, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "usuario");

        var foraDoEscopo = MemoryEntity.Restore(
            memory.Id,
            memory.Category,
            "Conteúdo alterado.",
            ProjectScope.Create("OutroProjeto"),
            0.8,
            0.5,
            memory.Status,
            memory.Provenance,
            memory.CreatedAt,
            memory.UpdatedAt,
            memory.SupersedesId,
            memory.Version);

        await Assert.ThrowsAsync<DomainRuleException>(() => fixture.Store.UpdateAsync(foraDoEscopo, "usuario"));
    }

    [Fact]
    public async Task RemoveAsync_e_idempotente_e_preserva_historico()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Conteúdo.", Scope, Provenance.User, 0.8, 0.5, Now, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "usuario");

        await fixture.Store.RemoveAsync(memory.Id, Scope, "usuario", "solicitação");
        await fixture.Store.RemoveAsync(memory.Id, Scope, "usuario"); // segunda chamada não deve falhar

        var found = await fixture.Store.FindAsync(memory.Id, Scope);

        Assert.NotNull(found);
        Assert.Equal(MemoryStatus.Discarded, found.Status);

        var versions = await fixture.Store.GetVersionsAsync(memory.Id);
        Assert.Equal(2, versions.Count);
        Assert.Equal(MemoryStatus.Discarded, versions[1].Status);
    }
}
