using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class IngestionCoordinatorTests
{
    [Fact]
    public async Task RunCycleAsync_processa_fonte_autorizada_e_registra_estado()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/anotacoes.md", "conteúdo para ingestão em background.");

        var report = await fixture.Coordinator.RunCycleAsync();

        Assert.Single(report.Scopes);
        Assert.True(report.Scopes[0].Succeeded);
        Assert.Equal(1, report.Created);

        var source = (await fixture.SourceStore.ListAsync(fixture.Scope)).Single();
        var state = await fixture.StateStore.FindAsync(source.Id);

        Assert.NotNull(state);
        Assert.Equal(fixture.Clock.UtcNow, state.LastScanAt);
        Assert.Null(state.LastError);
    }

    [Fact]
    public async Task RunCycleAsync_sem_fonte_autorizada_nao_processa_nada()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddUnauthorizedSourceAsync();
        fixture.WriteFile("docs/secreto.md", "não deve ser processado.");

        var report = await fixture.Coordinator.RunCycleAsync();

        Assert.Empty(report.Scopes);
        Assert.Empty(await fixture.DocumentStore.ListAsync(fixture.Scope));
    }

    [Fact]
    public async Task RunCycleAsync_adia_escopo_com_lease_em_uso()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();
        fixture.WriteFile("docs/conteudo.md", "conteúdo que aguarda o lease.");

        var acquiredByOther = await fixture.LockStore.TryAcquireAsync(
            $"ingestion:{fixture.Scope.Name}",
            "outra-execucao",
            TimeSpan.FromMinutes(5));

        Assert.True(acquiredByOther);

        var report = await fixture.Coordinator.RunCycleAsync();

        Assert.Single(report.Scopes);
        Assert.Null(report.Scopes[0].Report);
        Assert.Contains("Lease em uso", report.Scopes[0].FailureReason, StringComparison.Ordinal);
        Assert.Empty(await fixture.DocumentStore.ListAsync(fixture.Scope));
    }

    [Fact]
    public async Task RunCycleAsync_libera_o_lease_ao_concluir()
    {
        await using var fixture = await CreateFixtureAsync();
        await fixture.AddAuthorizedSourceAsync();

        await fixture.Coordinator.RunCycleAsync();

        var reacquired = await fixture.LockStore.TryAcquireAsync(
            $"ingestion:{fixture.Scope.Name}",
            "execucao-posterior",
            TimeSpan.FromMinutes(1));

        Assert.True(reacquired);
    }

    [Fact]
    public async Task RunCycleAsync_registra_falha_de_varredura_no_estado_da_fonte()
    {
        await using var fixture = await CreateFixtureAsync();

        // Fonte autorizada apontando para diretório inexistente: a falha precisa ficar visível.
        await fixture.AddSourceWithMissingRootAsync();

        var report = await fixture.Coordinator.RunCycleAsync();

        Assert.Single(report.Scopes);
        Assert.Equal(1, report.Failed);
        Assert.NotEmpty(report.Scopes[0].Report!.Failures);

        var source = (await fixture.SourceStore.ListAsync(fixture.Scope)).Single();
        var state = await fixture.StateStore.FindAsync(source.Id);

        Assert.NotNull(state);
        Assert.False(string.IsNullOrWhiteSpace(state.LastError));
    }

    private static async Task<IngestionFixture> CreateFixtureAsync()
    {
        var fixture = new IngestionFixture();
        await fixture.InitializeAsync();
        return fixture;
    }
}
