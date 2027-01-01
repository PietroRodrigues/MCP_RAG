using System.Collections.Concurrent;
using RAG.Domain.Contracts;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;
using RAG.Ingestion;
using RAG.MCP.Tests.Support;

namespace RAG.MCP.Tests;

/// <summary>
/// Concorrência com infraestrutura real (SQLite WAL, busy_timeout, leases de ingestão) —
/// seção 19 do PENDENCIAS_E_CLI: consultas simultâneas, gravações simultâneas,
/// consulta durante gravação e worker concorrente.
/// </summary>
public class ConcurrencyTests
{
    [Fact]
    public async Task Duas_consultas_simultaneas_retornam_os_mesmos_resultados()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/concorrente.md", "fragmento compartilhado para consulta concorrente FRTZQA.");
        await fixture.Ingestion.RunAsync(fixture.Scope);

        await fixture.MemoryTools.MemorySaveAsync(
            "memória compartilhada para consulta concorrente FRTZQA",
            fixture.Scope.Name);

        var query = "concorrente FRTZQA";

        var chunksA = Task.Run(() => fixture.RagTools.RagSearchAsync(query, fixture.Scope.Name));
        var chunksB = Task.Run(() => fixture.RagTools.RagSearchAsync(query, fixture.Scope.Name));
        var memoriesA = Task.Run(() => fixture.MemoryTools.MemorySearchAsync(query, fixture.Scope.Name));
        var memoriesB = Task.Run(() => fixture.MemoryTools.MemorySearchAsync(query, fixture.Scope.Name));

        await Task.WhenAll(chunksA, chunksB, memoriesA, memoriesB);

        var chunkIdsA = (await chunksA).Items.Select(i => i.ChunkId).ToArray();
        var chunkIdsB = (await chunksB).Items.Select(i => i.ChunkId).ToArray();
        Assert.Equal(chunkIdsA, chunkIdsB);
        Assert.NotEmpty(chunkIdsA);

        var memoryIdsA = (await memoriesA).Items.Select(i => i.MemoryId).ToArray();
        var memoryIdsB = (await memoriesB).Items.Select(i => i.MemoryId).ToArray();
        Assert.Equal(memoryIdsA, memoryIdsB);
    }

    [Fact]
    public async Task Gravacoes_simultaneas_persistem_todas_as_memorias()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        const int total = 12;

        var tasks = Enumerable.Range(0, total)
            .Select(index => Task.Run(() => fixture.MemoryTools.MemorySaveAsync(
                $"memória concorrente exclusiva número {index:00} CRNC{index:00}",
                fixture.Scope.Name)))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, result => Assert.True(result.Success));

        var persisted = await fixture.MemoryStore.QueryAsync(new MemoryQuery
        {
            Scope = fixture.Scope,
            Status = MemoryStatus.Active,
            MaxResults = 100,
        });

        Assert.Equal(total, persisted.Count);
    }

    [Fact]
    public async Task Consulta_durante_gravacao_nao_lanca_excecao_e_mantem_integridade()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        const int total = 8;
        var failures = new ConcurrentBag<Exception>();

        var writer = Task.Run(async () =>
        {
            for (var index = 0; index < total; index++)
            {
                try
                {
                    await fixture.MemoryTools.MemorySaveAsync(
                        $"gravação sob leitura concorrente índice {index:00} LITURA{index:00}",
                        fixture.Scope.Name);
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }
        });

        var reader1 = Task.Run(async () =>
        {
            while (!writer.IsCompleted)
            {
                try
                {
                    await fixture.MemoryTools.MemorySearchAsync("leitura concorrente LITURA", fixture.Scope.Name);
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }
        });

        var reader2 = Task.Run(async () =>
        {
            while (!writer.IsCompleted)
            {
                try
                {
                    await fixture.MemoryTools.MemoryContextAsync(fixture.Scope.Name);
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }
        });

        await Task.WhenAll(writer, reader1, reader2);

        Assert.Empty(failures);

        var persisted = await fixture.MemoryStore.QueryAsync(new MemoryQuery
        {
            Scope = fixture.Scope,
            Status = MemoryStatus.Active,
            MaxResults = 100,
        });

        Assert.Equal(total, persisted.Count);
    }

    [Fact]
    public async Task Ciclos_de_ingestao_simultaneos_indexam_documentos_uma_unica_vez()
    {
        await using var fixture = new McpToolFixture();
        await fixture.InitializeAsync();

        var source = await fixture.AddAuthorizedSourceAsync();
        fixture.WriteSourceFile("docs/ciclo-a.md", "documento do ciclo concorrente A CICLOA.");
        fixture.WriteSourceFile("docs/ciclo-b.md", "documento do ciclo concorrente B CICLOB.");

        var coordinator = new IngestionCoordinator(
            fixture.SourceStore,
            new SqliteIngestionLockStore(fixture.Database, fixture.Clock),
            new SqliteIngestionStateStore(fixture.Database),
            fixture.Ingestion,
            new GuidIdGenerator(),
            fixture.Clock,
            new IngestionCoordinatorOptions { LeaseDuration = TimeSpan.FromSeconds(30) });

        var cycleA = Task.Run(() => coordinator.RunCycleAsync());
        var cycleB = Task.Run(() => coordinator.RunCycleAsync());
        var reports = await Task.WhenAll(cycleA, cycleB);

        // Nenhum ciclo falha: lease em uso é registrado como aviso, não como exceção.
        Assert.All(reports.SelectMany(report => report.Scopes), scopeReport =>
            Assert.True(scopeReport.FailureReason is null
                || scopeReport.FailureReason.Contains("Lease", StringComparison.OrdinalIgnoreCase)));

        var documents = await fixture.DocumentStore.ListAsync(fixture.Scope);

        Assert.Equal(2, documents.Count);
        Assert.All(documents, document =>
        {
            Assert.Equal(DocumentStatus.Indexed, document.Status);
            Assert.True(document.ChunkCount > 0);
        });

        // Sem duplicação por reprocessamento: cada caminho aparece exatamente uma vez.
        var paths = documents.Select(document => document.Path).ToArray();
        Assert.Equal(paths.Length, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var search = await fixture.RagTools.RagSearchAsync("ciclo concorrente CICLOA CICLOB", fixture.Scope.Name);
        Assert.Contains(search.Items, item => item.SourcePath.Contains("ciclo-a", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(search.Items, item => item.SourcePath.Contains("ciclo-b", StringComparison.OrdinalIgnoreCase));
    }
}
