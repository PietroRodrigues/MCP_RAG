using ModelContextProtocol;
using RAG.Domain.Exceptions;
using RAG.Domain.ValueObjects;

namespace RAG.MCP.Server.Tools;

/// <summary>
/// Validações comuns das ferramentas MCP. Erros de entrada viram <see cref="McpErrorCode.InvalidParams"/>
/// e recursos ausentes <see cref="McpErrorCode.ResourceNotFound"/>, mantendo o Harness informado
/// sem vazar caminhos absolutos nem conteúdo fora do escopo.
/// </summary>
internal static class McpToolGuard
{
    public static ProjectScope ResolveScope(string? projectScope)
    {
        if (string.IsNullOrWhiteSpace(projectScope))
        {
            throw new McpProtocolException("Escopo de projeto é obrigatório.", McpErrorCode.InvalidParams);
        }

        try
        {
            return ProjectScope.Create(projectScope);
        }
        catch (DomainRuleException exception)
        {
            throw new McpProtocolException(exception.Message, McpErrorCode.InvalidParams);
        }
    }

    public static string ValidateContent(string? content, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new McpProtocolException("Conteúdo é obrigatório.", McpErrorCode.InvalidParams);
        }

        if (content.Length > maxLength)
        {
            throw new McpProtocolException($"Conteúdo excede o limite de {maxLength} caracteres.", McpErrorCode.InvalidParams);
        }

        return content.Trim();
    }

    public static string ValidateQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new McpProtocolException("Consulta é obrigatória.", McpErrorCode.InvalidParams);
        }

        return query.Trim();
    }

    public static void ValidateReason(string? reason)
    {
        if (reason is { Length: > 500 })
        {
            throw new McpProtocolException("Motivo excede o limite de 500 caracteres.", McpErrorCode.InvalidParams);
        }
    }
}
