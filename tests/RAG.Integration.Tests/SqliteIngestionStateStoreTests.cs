using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;
using RAG.Infrastructure.Persistence;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class SqliteIngestionStateStoreTests
{
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public async Task SaveAsync_e_FindAsync_retornam_o_estado_da_fonte()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var sourceId = await CreateSourceAsync(fixture);
        var store = new SqliteIngestionStateStore(fixture.Database);

        await store.SaveAsync(new IngestionState(sourceId, fixture.Clock.UtcNow, null, fixture.Clock.UtcNow));

        var state = await store.FindAsync(sourceId);

        Assert.NotNull(state);
        Assert.Equal(sourceId, state.SourceId);
        Assert.Equal(fixture.Clock.UtcNow, state.LastScanAt);
        Assert.Null(state.LastError);
    }

    [Fact]
    public async Task SaveAsync_substitui_o_estado_anterior_para_a_mesma_fonte()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var sourceId = await CreateSourceAsync(fixture);
        var store = new SqliteIngestionStateStore(fixture.Database);

        await store.SaveAsync(new IngestionState(sourceId, fixture.Clock.UtcNow, "falha antiga", fixture.Clock.UtcNow));

        var successTime = fixture.Clock.UtcNow.AddMinutes(5);
        await store.SaveAsync(new IngestionState(sourceId, successTime, null, successTime));

        var state = await store.FindAsync(sourceId);

        Assert.NotNull(state);
        Assert.Equal(successTime, state.LastScanAt);
        Assert.Null(state.LastError);
    }

    [Fact]
    public async Task FindAsync_para_fonte_desconhecida_retorna_nulo()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();
        var store = new SqliteIngestionStateStore(fixture.Database);

        Assert.Null(await store.FindAsync(Guid.NewGuid()));
    }

    private static async Task<Guid> CreateSourceAsync(MemoryStoreFixture fixture)
    {
        var source = Source.Create(Guid.NewGuid(), Path.GetTempPath(), Scope, fixture.Clock.UtcNow).Authorize(fixture.Clock.UtcNow);

        await new SqliteSourceStore(fixture.Database).AddAsync(source);

        return source.Id;
    }
}
