using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Integration.Tests.Support;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.Integration.Tests;

public class SqliteConcurrencyTests
{
    private static readonly ProjectScope Scope = ProjectScope.Create("Concorrente");

    [Fact]
    public async Task Escritas_concorrentes_nao_perdem_registros()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        const int total = 25;

        var tarefas = Enumerable.Range(0, total)
            .Select(index => Task.Run(async () =>
            {
                var memory = MemoryEntity.Create(
                    Guid.NewGuid(),
                    MemoryCategory.Semantic,
                    $"Memória concorrente {index}.",
                    Scope,
                    Provenance.User,
                    0.5,
                    0.5,
                    DateTimeOffset.UtcNow,
                    MemoryStatus.Active);

                await fixture.Store.AddAsync(memory, "teste");
            }))
            .ToArray();

        await Task.WhenAll(tarefas);

        var memories = await fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, MaxResults = 100 });

        Assert.Equal(total, memories.Count);
        Assert.Equal(total, memories.Select(memory => memory.Id).Distinct().Count());
    }

    [Fact]
    public async Task Leitura_concorrente_enquanto_ha_escrita_nao_e_bloqueada()
    {
        await using var fixture = new MemoryStoreFixture();
        await fixture.InitializeAsync();

        var memory = MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Memória inicial.", Scope, Provenance.User, 0.5, 0.5, DateTimeOffset.UtcNow, MemoryStatus.Active);
        await fixture.Store.AddAsync(memory, "teste");

        var escrita = fixture.Store.AddAsync(
            MemoryEntity.Create(Guid.NewGuid(), MemoryCategory.Semantic, "Memória em escrita.", Scope, Provenance.User, 0.5, 0.5, DateTimeOffset.UtcNow, MemoryStatus.Active),
            "teste");

        var leitura = fixture.Store.QueryAsync(new MemoryQuery { Scope = Scope, MaxResults = 10 });

        await Task.WhenAll(escrita, leitura);

        Assert.Equal(2, (await leitura).Count);
    }
}
