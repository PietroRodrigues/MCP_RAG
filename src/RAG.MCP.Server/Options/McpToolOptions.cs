namespace RAG.MCP.Server.Options;

/// <summary>
/// Limites aplicados pelas ferramentas MCP. Mantêm o servidor resiliente a requisições excessivas
/// (seção 7 do ArquiteturaBase: evitar devolver grandes quantidades de dados irrelevantes).
/// </summary>
public sealed record McpToolOptions
{
    public const int DefaultMaxContentLength = 20_000;
    public const int DefaultMaxResults = 10;
    public const int DefaultMaxResultsCeiling = 50;
    public const int DefaultMaxChunksPerSource = 20;

    /// <summary>Tamanho máximo aceito para conteúdo de memória.</summary>
    public int MaxContentLength { get; init; } = DefaultMaxContentLength;

    /// <summary>Limite padrão de resultados quando a requisição não informa valor.</summary>
    public int MaxResults { get; init; } = DefaultMaxResults;

    /// <summary>Teto rígido de resultados, independentemente do valor solicitado.</summary>
    public int MaxResultsCeiling { get; init; } = DefaultMaxResultsCeiling;

    /// <summary>Máximo de fragmentos devolvidos por <c>rag_get_source</c>.</summary>
    public int MaxChunksPerSource { get; init; } = DefaultMaxChunksPerSource;

    /// <summary>Resolve o limite de resultados aplicando o teto rígido.</summary>
    public int ResolveMaxResults(int? requested) =>
        Math.Clamp(requested is > 0 ? requested.Value : MaxResults, 1, MaxResultsCeiling);
}
