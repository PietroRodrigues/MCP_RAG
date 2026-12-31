using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;

namespace RAG.Ingestion;

/// <summary>
/// Coordena ciclos de ingestão: descobre os escopos com fontes autorizadas, adquire lease
/// por escopo (evitando processamento duplicado), executa o pipeline, registra o estado das
/// fontes e libera o lease. Falhas são sempre registradas, nunca silenciadas.
/// </summary>
public sealed class IngestionCoordinator
{
    private readonly ISourceStore _sourceStore;
    private readonly IIngestionLockStore _lockStore;
    private readonly IIngestionStateStore _stateStore;
    private readonly IngestionPipeline _pipeline;
    private readonly IIdGenerator _idGenerator;
    private readonly IClock _clock;
    private readonly IngestionCoordinatorOptions _options;

    public IngestionCoordinator(
        ISourceStore sourceStore,
        IIngestionLockStore lockStore,
        IIngestionStateStore stateStore,
        IngestionPipeline pipeline,
        IIdGenerator idGenerator,
        IClock clock,
        IngestionCoordinatorOptions? options = null)
    {
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));
        _lockStore = lockStore ?? throw new ArgumentNullException(nameof(lockStore));
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _idGenerator = idGenerator ?? throw new ArgumentNullException(nameof(idGenerator));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? new IngestionCoordinatorOptions();
    }

    /// <summary>Executa um ciclo de ingestão para todos os escopos elegíveis.</summary>
    public async Task<IngestionCycleReport> RunCycleAsync(CancellationToken cancellationToken = default)
    {
        var scopes = await _sourceStore.ListScopesAsync(cancellationToken);
        var ownerId = _idGenerator.NewId().ToString("N");
        var reports = new List<IngestionScopeReport>(scopes.Count);

        foreach (var scope in scopes)
        {
            var lockKey = $"{_options.LockKeyPrefix}:{scope.Name}";
            var acquired = await _lockStore.TryAcquireAsync(lockKey, ownerId, _options.LeaseDuration, cancellationToken);

            if (!acquired)
            {
                reports.Add(new IngestionScopeReport(scope.Name, null, "Lease em uso por outra execução."));
                continue;
            }

            try
            {
                var report = await _pipeline.RunAsync(scope, cancellationToken);

                await RecordStateAsync(scope, report, cancellationToken);

                reports.Add(new IngestionScopeReport(scope.Name, report, null));
            }
            catch (Exception exception)
            {
                // Falha de ciclo: registrada em todas as fontes do escopo até a próxima varredura bem-sucedida.
                await RecordFailureAsync(scope, exception.Message, cancellationToken);

                reports.Add(new IngestionScopeReport(scope.Name, null, exception.Message));
            }
            finally
            {
                await _lockStore.ReleaseAsync(lockKey, ownerId, cancellationToken);
            }
        }

        return new IngestionCycleReport(reports);
    }

    private async Task RecordStateAsync(
        ProjectScope scope,
        IngestionReport report,
        CancellationToken cancellationToken)
    {
        var sources = await _sourceStore.ListAsync(scope, onlyAuthorized: true, cancellationToken);
        var now = _clock.UtcNow;

        foreach (var source in sources)
        {
            var failure = report.Failures
                .FirstOrDefault(item => string.Equals(item.SourceRoot, source.RootPath, StringComparison.Ordinal));

            await _stateStore.SaveAsync(
                new IngestionState(source.Id, now, failure?.Reason, now),
                cancellationToken);
        }
    }

    private async Task RecordFailureAsync(ProjectScope scope, string reason, CancellationToken cancellationToken)
    {
        var sources = await _sourceStore.ListAsync(scope, onlyAuthorized: true, cancellationToken);
        var now = _clock.UtcNow;

        foreach (var source in sources)
        {
            await _stateStore.SaveAsync(new IngestionState(source.Id, null, reason, now), cancellationToken);
        }
    }
}
