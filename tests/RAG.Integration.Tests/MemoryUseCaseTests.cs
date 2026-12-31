using RAG.Application.UseCases;
using RAG.Domain.Contracts;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;
using RAG.Memory;

namespace RAG.Integration.Tests;

public class MemoryUseCaseTests
{
    [Fact]
    public async Task SaveMemoryUseCase_persiste_memoria_valida()
    {
        await using var fixture = await CreateFixtureAsync();
        var useCase = new SaveMemoryUseCase(fixture.Pipeline);

        var outcome = await useCase.ExecuteAsync(
            new SaveMemoryCommand("O MCP_RAG expõe memória persistente via SQLite local.", MemoryCategory.Semantic, Provenance.User, 0.7, 0.9, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Persisted, outcome.Result);

        var memory = await fixture.MemoryStore.FindAsync(outcome.MemoryId!.Value, fixture.Scope);
        Assert.NotNull(memory);
        Assert.Equal(MemoryStatus.Active, memory.Status);
    }

    [Fact]
    public async Task SaveMemoryUseCase_rejeita_conteudo_abaixo_do_minimo()
    {
        await using var fixture = await CreateFixtureAsync();
        var useCase = new SaveMemoryUseCase(fixture.Pipeline);

        var outcome = await useCase.ExecuteAsync(
            new SaveMemoryCommand("  ", null, Provenance.User, 0.5, 0.9, "usuario"),
            fixture.Scope);

        Assert.Equal(MemoryProcessingResult.Rejected, outcome.Result);
        Assert.Null(outcome.MemoryId);
    }

    [Fact]
    public async Task UpdateMemoryUseCase_atualiza_conteudo_e_registra_versão()
    {
        await using var fixture = await CreateFixtureAsync();

        var memory = MemoryEntityFixture.Create("Conteúdo original da memória.", MemoryCategory.Semantic, 0.7);
        await fixture.MemoryStore.AddAsync(memory, "usuario");

        var useCase = new UpdateMemoryUseCase(fixture.MemoryStore, fixture.Clock);
        fixture.Clock.Advance(TimeSpan.FromMinutes(15));

        var updated = await useCase.ExecuteAsync(
            memory.Id,
            "Conteúdo corrigido da memória.",
            0.9,
            fixture.Scope,
            "usuario",
            "correção informada pelo usuário");

        Assert.NotNull(updated);
        Assert.Equal(2, updated.Version);
        Assert.Equal("Conteúdo corrigido da memória.", updated.Content);

        var versions = await fixture.MemoryStore.GetVersionsAsync(memory.Id);
        Assert.Equal(2, versions.Count);
        Assert.Equal("correção informada pelo usuário", versions[1].Reason);
    }

    [Fact]
    public async Task UpdateMemoryUseCase_retorna_nulo_para_memoria_fora_do_escopo()
    {
        await using var fixture = await CreateFixtureAsync();

        var memory = MemoryEntityFixture.Create("Memória de outro projeto.", MemoryCategory.Semantic, 0.7, ProjectScope.Create("OutroProjeto"));
        await fixture.MemoryStore.AddAsync(memory, "usuario");

        var useCase = new UpdateMemoryUseCase(fixture.MemoryStore, fixture.Clock);

        var updated = await useCase.ExecuteAsync(memory.Id, "tentativa indevida", 0.9, fixture.Scope, "usuario");

        Assert.Null(updated);
    }

    [Fact]
    public async Task ForgetMemoryUseCase_marca_memoria_como_descartada()
    {
        await using var fixture = await CreateFixtureAsync();

        var memory = MemoryEntityFixture.Create("Memória a ser esquecida.", MemoryCategory.Episodic, 0.7);
        await fixture.MemoryStore.AddAsync(memory, "usuario");

        var useCase = new ForgetMemoryUseCase(fixture.MemoryStore);

        var removed = await useCase.ExecuteAsync(memory.Id, fixture.Scope, "usuario", "solicitação do usuário");

        Assert.True(removed);

        var found = await fixture.MemoryStore.FindAsync(memory.Id, fixture.Scope);
        Assert.NotNull(found);
        Assert.Equal(MemoryStatus.Discarded, found.Status);
    }

    [Fact]
    public async Task ForgetMemoryUseCase_retorna_falso_para_memoria_inexistente()
    {
        await using var fixture = await CreateFixtureAsync();
        var useCase = new ForgetMemoryUseCase(fixture.MemoryStore);

        var removed = await useCase.ExecuteAsync(Guid.NewGuid(), fixture.Scope, "usuario");

        Assert.False(removed);
    }

    private static async Task<MemoryEvolutionFixture> CreateFixtureAsync()
    {
        var fixture = new MemoryEvolutionFixture();
        await fixture.InitializeAsync();
        return fixture;
    }
}
