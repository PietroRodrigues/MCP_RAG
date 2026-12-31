namespace RAG.Ingestion;

/// <summary>Resultado do ciclo de ingestão de um escopo.</summary>
public sealed record IngestionScopeReport(string Scope, IngestionReport? Report, string? FailureReason)
{
    public bool Succeeded => FailureReason is null;
}

/// <summary>Resultado completo de um ciclo de ingestão, cobrindo todos os escopos elegíveis.</summary>
public sealed record IngestionCycleReport(IReadOnlyList<IngestionScopeReport> Scopes)
{
    public int Created => Scopes.Sum(scope => scope.Report?.Created ?? 0);

    public int Updated => Scopes.Sum(scope => scope.Report?.Updated ?? 0);

    public int Unchanged => Scopes.Sum(scope => scope.Report?.Unchanged ?? 0);

    public int Missing => Scopes.Sum(scope => scope.Report?.Missing ?? 0);

    public int Failed => Scopes.Sum(scope => scope.Report?.Failed ?? 0)
                          + Scopes.Count(scope => !scope.Succeeded);

    public int SkippedScopes => Scopes.Count(scope => scope.Report is null && scope.Succeeded);
}
