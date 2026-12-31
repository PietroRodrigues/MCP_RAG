namespace RAG.Host.Configuration;

/// <summary>
/// Configuração de observabilidade (seção 3 do ArquiteturaBase: OpenTelemetry).
/// Desligada por padrão: evita dependência de coletador local e ruído em execução comum.
/// </summary>
public sealed class RagObservabilityOptions
{
    public const string DefaultOtlpEndpoint = "http://localhost:4317";

    /// <summary>Ativa traces e métricas com exportação OTLP.</summary>
    public bool Enabled { get; set; }

    /// <summary>Endpoint OTLP (gRPC) do coletador.</summary>
    public string OtlpEndpoint { get; set; } = DefaultOtlpEndpoint;

    /// <summary>Nome do serviço reportado em traces e métricas.</summary>
    public string ServiceName { get; set; } = "rag-memory";
}
