namespace RAG.Host.Configuration;

/// <summary>
/// Configurações da aplicação RAG, vinculadas à seção "Rag" do appsettings.
/// Valores default mantêm o sistema executável local sem configuração obrigatória.
/// </summary>
public sealed class RagOptions
{
    public const string SectionName = "Rag";

    /// <summary>Caminho do banco SQLite local (ADR-0002).</summary>
    public string DatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAG",
        "rag.db");

    /// <summary>
    /// Transporte MCP em uso: "http" (Streamable HTTP, padrão) ou "stdio" (processo local).
    /// No modo STDIO o Kestrel não é iniciado, evitando interferência do servidor HTTP no canal de protocolo.
    /// </summary>
    public string Transport { get; set; } = "http";

    /// <summary>Caminho relativo do endpoint MCP no modo HTTP.</summary>
    public string McpEndpoint { get; set; } = "/mcp";

    /// <summary>Configurações do gerador de embeddings (ADR-0007).</summary>
    public RagEmbeddingsOptions Embeddings { get; set; } = new();

    /// <summary>Limites de recuperação aplicados às respostas (seção 7 do ArquiteturaBase).</summary>
    public RagRetrievalOptions Retrieval { get; set; } = new();

    /// <summary>Processamento em background de ingestão (seção 6 do ArquiteturaBase).</summary>
    public RagIngestionOptions Ingestion { get; set; } = new();

    /// <summary>Autorização por identidade (seção 11 do ArquiteturaBase).</summary>
    public RagAuthorizationOptions Authorization { get; set; } = new();

    /// <summary>Observabilidade com OpenTelemetry (seção 3 do ArquiteturaBase).</summary>
    public RagObservabilityOptions Observability { get; set; } = new();
}

/// <summary>
/// Autorização por identidade. Quando desativada (padrão local), qualquer escopo é permitido;
/// quando ativada, apenas identidades configuradas acessam os escopos listados.
/// </summary>
public sealed class RagAuthorizationOptions
{
    public bool Enabled { get; set; }

    /// <summary>Mapa de identidade para escopos autorizados.</summary>
    public Dictionary<string, List<string>> Identities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class RagIngestionOptions
{
    /// <summary>Permite desligar a ingestão em background sem recompilar.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Intervalo entre ciclos de reconciliação, em segundos.</summary>
    public int IntervalSeconds { get; set; } = 300;

    /// <summary>Duração do lease por escopo, em segundos; controla recuperação após queda de processo.</summary>
    public int LeaseSeconds { get; set; } = 120;
}

public sealed class RagEmbeddingsOptions
{
    /// <summary>
    /// Provider de embeddings em uso. Valores previstos: "hashing" (determinístico e local) e "onnx" (modelo local).
    /// Providers remotos permanecem desabilitados por configuração, conforme a restrição de localidade.
    /// </summary>
    public string Provider { get; set; } = "hashing";
}

public sealed class RagRetrievalOptions
{
    /// <summary>Limite padrão de resultados devolvidos ao Harness.</summary>
    public int MaxResults { get; set; } = 10;

    /// <summary>Teto rígido de resultados, independentemente do valor solicitado.</summary>
    public int MaxResultsCeiling { get; set; } = 50;
}
