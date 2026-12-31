using RAG.Infrastructure.Persistence;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class SqliteIngestionLockStoreTests
{
    [Fact]
    public async Task TryAcquireAsync_impede_aquisição_concurrente_pelo_mesmo_escopo()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();
        var store = new SqliteIngestionLockStore(fixture.Database, fixture.Clock);

        var first = await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-a", TimeSpan.FromMinutes(5));
        var second = await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-b", TimeSpan.FromMinutes(5));

        Assert.True(first);
        Assert.False(second);
    }

    [Fact]
    public async Task ReleaseAsync_por_proprietário_diferente_não_libera_o_lease()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();
        var store = new SqliteIngestionLockStore(fixture.Database, fixture.Clock);

        await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-a", TimeSpan.FromMinutes(5));
        await store.ReleaseAsync("ingestion:MCP_RAG", "execucao-b");

        var reacquired = await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-b", TimeSpan.FromMinutes(5));

        Assert.False(reacquired);
    }

    [Fact]
    public async Task TryAcquireAsync_retoma_o_lease_após_expiração()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();
        var store = new SqliteIngestionLockStore(fixture.Database, fixture.Clock);

        await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-caida", TimeSpan.FromSeconds(60));
        fixture.Clock.Advance(TimeSpan.FromSeconds(61));

        var reacquired = await store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-nova", TimeSpan.FromSeconds(60));

        Assert.True(reacquired);
    }

    [Fact]
    public async Task TryAcquireAsync_com_duracao_invalida_lança_exceção()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();
        var store = new SqliteIngestionLockStore(fixture.Database, fixture.Clock);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.TryAcquireAsync("ingestion:MCP_RAG", "execucao-a", TimeSpan.Zero));
    }
}
