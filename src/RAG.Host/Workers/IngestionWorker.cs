using RAG.Host.Configuration;
using RAG.Host.Observability;
using RAG.Ingestion;

namespace RAG.Host.Workers;

/// <summary>
/// Executa ciclos periódicos de ingestão (seção 6 do ArquiteturaBase). A reconciliação por hash
/// é a fonte de verdade: eventos do sistema de arquivos são apenas sinalização e podem ser perdidos.
/// </summary>
public sealed class IngestionWorker : BackgroundService
{
    private readonly IngestionCoordinator _coordinator;
    private readonly RagIngestionOptions _options;
    private readonly ILogger<IngestionWorker> _logger;

    public IngestionWorker(IngestionCoordinator coordinator, RagIngestionOptions options, ILogger<IngestionWorker> logger)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Ingestão em background desativada por configuração (Rag:Ingestion:Enabled = false).");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, _options.IntervalSeconds)));

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunCycleSafelyAsync(stoppingToken);

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunCycleSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var activity = RagDiagnostics.ActivitySource.StartActivity("rag.ingestion.cycle");

            var report = await _coordinator.RunCycleAsync(stoppingToken);

            RagDiagnostics.RecordCycle(new IngestionCycleSummary(
                report.Created,
                report.Updated,
                report.Unchanged,
                report.Missing,
                report.Failed));

            activity?.SetTag("rag.ingestion.scopes", report.Scopes.Count);
            activity?.SetTag("rag.ingestion.failed", report.Failed);

            _logger.LogInformation(
                "Ciclo de ingestão concluído: {Scopes} escopo(s), {Created} criado(s), {Updated} atualizado(s), {Unchanged} inalterado(s), {Missing} ausente(s), {Failed} falha(s), {Skipped} escopo(s) adiado(s).",
                report.Scopes.Count,
                report.Created,
                report.Updated,
                report.Unchanged,
                report.Missing,
                report.Failed,
                report.SkippedScopes);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Encerramento normal do host.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Falha inesperada no ciclo de ingestão.");
        }
    }
}
