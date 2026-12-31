using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Infrastructure.Persistence;
using RAG.Integration.Tests.Support;

namespace RAG.Integration.Tests;

public class AuditStoreTests
{
    private static readonly ProjectScope Scope = ProjectScope.Create("MCP_RAG");

    [Fact]
    public async Task Gravacao_de_memoria_registra_auditoria()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntityFixture.Create("Conhecimento auditável.", MemoryCategory.Semantic, 0.9);
        await fixture.Store.AddAsync(memory, "usuario", "registro inicial");

        var entries = await QueryAsync(fixture, new AuditQuery { Scope = Scope, MaxResults = 10 });

        var entry = Assert.Single(entries);
        Assert.Equal(AuditAction.MemorySave, entry.Action);
        Assert.Equal(AuditOutcome.Success, entry.Outcome);
        Assert.Equal("usuario", entry.Actor);
        Assert.Equal(memory.Id.ToString(), entry.EntityId);
        Assert.Equal("registro inicial", entry.Detail);
    }

    [Fact]
    public async Task Atualizacao_e_exclusao_de_memoria_registram_acoes_distintas()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntityFixture.Create("Conhecimento original.", MemoryCategory.Semantic, 0.9);
        await fixture.Store.AddAsync(memory, "usuario");

        var updated = memory.UpdateContent("Conhecimento corrigido.", 0.95, fixture.Clock.UtcNow.AddMinutes(5));
        await fixture.Store.UpdateAsync(updated, "usuario", "correção");

        await fixture.Store.RemoveAsync(memory.Id, Scope, "usuario", "solicitação");

        var entries = await QueryAsync(fixture, new AuditQuery { Scope = Scope, MaxResults = 10 });

        Assert.Equal(3, entries.Count);
        Assert.Contains(entries, entry => entry.Action == AuditAction.MemorySave);
        Assert.Contains(entries, entry => entry.Action == AuditAction.MemoryUpdate);
        Assert.Contains(entries, entry => entry.Action == AuditAction.MemoryForget);
    }

    [Fact]
    public async Task Vinculo_entre_memorias_registra_auditoria()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var first = MemoryEntityFixture.Create("Primeira memória.", MemoryCategory.Semantic, 0.9);
        var second = MemoryEntityFixture.Create("Segunda memória.", MemoryCategory.Semantic, 0.8);

        await fixture.Store.AddAsync(first, "usuario");
        await fixture.Store.AddAsync(second, "usuario");
        await fixture.Store.AddLinkAsync(first.Id, second.Id, MemoryLinkKind.Related, Scope);

        var entries = await QueryAsync(fixture, new AuditQuery { Scope = Scope, Action = AuditAction.MemoryLink, MaxResults = 10 });

        var entry = Assert.Single(entries);
        Assert.Equal(first.Id.ToString(), entry.EntityId);
        Assert.Contains(second.Id.ToString(), entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mudanca_de_autorizacao_de_fonte_registra_auditoria()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var sourceStore = new SqliteSourceStore(fixture.Database);
        var source = Source.Create(Guid.NewGuid(), Path.GetTempPath(), Scope, fixture.Clock.UtcNow);

        await sourceStore.AddAsync(source);
        await sourceStore.UpdateAsync(source.Authorize(fixture.Clock.UtcNow.AddMinutes(1)));
        await sourceStore.UpdateAsync(source.Revoke());

        var entries = await QueryAsync(fixture, new AuditQuery { Scope = Scope, MaxResults = 10 });

        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, entry => entry.Action == AuditAction.SourceAuthorize);
        Assert.Contains(entries, entry => entry.Action == AuditAction.SourceRevoke);
    }

    [Fact]
    public async Task QueryAsync_filtra_por_escopo_e_nao_vaza_outro_escopo()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntityFixture.Create("Memória do projeto principal.", MemoryCategory.Semantic, 0.9);
        await fixture.Store.AddAsync(memory, "usuario");

        var outroEscopo = ProjectScope.Create("OutroProjeto");
        var entries = await QueryAsync(fixture, new AuditQuery { Scope = outroEscopo, MaxResults = 10 });

        Assert.Empty(entries);
    }

    private static async Task<IReadOnlyList<AuditEntry>> QueryAsync(MemoryStoreFixture fixture, AuditQuery query) =>
        await new SqliteAuditStore(fixture.Database).QueryAsync(query);
}
