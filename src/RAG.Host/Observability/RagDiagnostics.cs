using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace RAG.Host.Observability;

/// <summary>
/// Instrumentação de domínio do RAG (seção 11 do ArquiteturaBase). Mantida no host para que
/// as bibliotecas permaneçam livres de dependência de observabilidade.
/// </summary>
public static class RagDiagnostics
{
    /// <summary>Nome do ActivitySource usado em traces de domínio.</summary>
    public const string ActivitySourceName = "RAG.Ingestion";

    /// <summary>Nome do Meter usado em métricas de domínio.</summary>
    public const string MeterName = "RAG.Ingestion";

    private static readonly ActivitySource ActivitySourceInstance = new(ActivitySourceName);
    private static readonly Meter MeterInstance = new(MeterName);

    private static readonly Counter<long> ProcessedFiles = MeterInstance.CreateCounter<long>(
        "rag.ingestion.files",
        unit: "{fragmento}",
        description: "Fragmentos processados pela ingestão em background, por desfecho.");

    /// <summary>ActivitySource de domínio (ciclos de ingestão).</summary>
    public static ActivitySource ActivitySource => ActivitySourceInstance;

    /// <summary>Registra o desfecho de um ciclo de ingestão nas métricas.</summary>
    public static void RecordCycle(IngestionCycleSummary summary)
    {
        ProcessedFiles.Add(summary.Created, new KeyValuePair<string, object?>("outcome", "created"));
        ProcessedFiles.Add(summary.Updated, new KeyValuePair<string, object?>("outcome", "updated"));
        ProcessedFiles.Add(summary.Unchanged, new KeyValuePair<string, object?>("outcome", "unchanged"));
        ProcessedFiles.Add(summary.Missing, new KeyValuePair<string, object?>("outcome", "missing"));
        ProcessedFiles.Add(summary.Failed, new KeyValuePair<string, object?>("outcome", "failed"));
    }
}

/// <summary>Resumo de um ciclo de ingestão usado em métricas.</summary>
public readonly record struct IngestionCycleSummary(int Created, int Updated, int Unchanged, int Missing, int Failed);
