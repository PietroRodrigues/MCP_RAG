using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using RAG.MCP.Server.Tools;

namespace RAG.MCP.Server;

/// <summary>
/// Registro das ferramentas MCP no servidor. Mantém o composition root do host simples
/// e isola o SDK MCP deste restante do projeto (ADR-0003).
/// </summary>
public static class McpToolRegistration
{
    /// <summary>Registra as ferramentas de memória e de recuperação de documentos.</summary>
    public static IMcpServerBuilder AddRagMcpTools(this IMcpServerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder
            .WithTools<MemoryTools>()
            .WithTools<RagTools>();
    }
}
