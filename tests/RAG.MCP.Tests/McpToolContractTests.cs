using System.Reflection;
using ModelContextProtocol.Server;
using RAG.MCP.Server.Tools;

namespace RAG.MCP.Tests;

/// <summary>
/// Garante que a superfície de ferramentas exposta ao Harness permanece fiel ao contrato
/// definido em <c>Docs/protocol/01-Contrato-MCP.md</c>.
/// </summary>
public class McpToolContractTests
{
    private static readonly string[] ExpectedTools =
    [
        "memory_save",
        "memory_update",
        "memory_forget",
        "memory_search",
        "memory_retrieve",
        "memory_context",
        "rag_search",
        "rag_get_source",
    ];

    [Fact]
    public void Tipos_de_ferramenta_são_marcados_com_McpServerToolType()
    {
        Assert.NotNull(TypeInfo(typeof(MemoryTools)).GetCustomAttribute<McpServerToolTypeAttribute>());
        Assert.NotNull(TypeInfo(typeof(RagTools)).GetCustomAttribute<McpServerToolTypeAttribute>());
    }

    [Fact]
    public void Superficie_de_ferramentas_corresponde_ao_contrato()
    {
        var declared = DeclaredToolNames();

        Assert.Equal(ExpectedTools.Length, declared.Count);
        Assert.Equal(ExpectedTools.Order(StringComparer.Ordinal), declared.Order(StringComparer.Ordinal));
        Assert.Equal(declared.Count, declared.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Todas_as_ferramentas_são_metodos_publicos_e_assíncronos()
    {
        var methods = ToolMethods();

        Assert.All(methods, method =>
        {
            Assert.True(method.IsPublic, $"{method.Name} deve ser público.");
            Assert.True(
                method.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() == typeof(Task<>),
                $"{method.Name} deve retornar Task<> para suportar cancelamento e assincronismo.");
        });
    }

    private static IReadOnlyList<string> DeclaredToolNames() =>
        ToolMethods()
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()!.Name ?? method.Name)
            .ToList();

    private static IReadOnlyList<MethodInfo> ToolMethods() =>
        new[] { typeof(MemoryTools), typeof(RagTools) }
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .ToList();

    private static TypeInfo TypeInfo(Type type) => type.GetTypeInfo();
}
