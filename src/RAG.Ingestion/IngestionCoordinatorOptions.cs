namespace RAG.Ingestion;

/// <summary>Parâmetros do coordenador de ciclos de ingestão.</summary>
public sealed record IngestionCoordinatorOptions
{
    public const int DefaultLeaseSeconds = 120;

    /// <summary>Duração do lease por escopo; execuções concorrentes são bloqueadas enquanto válido.</summary>
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromSeconds(DefaultLeaseSeconds);

    /// <summary>Prefixo das chaves de lease, permitido para separar ambientes no mesmo banco.</summary>
    public string LockKeyPrefix { get; init; } = "ingestion";
}
