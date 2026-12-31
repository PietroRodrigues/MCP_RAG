namespace RAG.Ingestion;

/// <summary>Resultado de uma execução do pipeline de ingestão.</summary>
public sealed record IngestionReport(
    int SourcesProcessed,
    int Created,
    int Updated,
    int Unchanged,
    int Missing,
    int Failed,
    IReadOnlyList<IngestionFailure> Failures);

/// <summary>Falha registrada durante a ingestão; erros nunca são silenciados.</summary>
public sealed record IngestionFailure(string SourceRoot, string? RelativePath, string Reason);
