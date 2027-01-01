using Alma.ProcessManager;

namespace Alma.CLI;

/// <summary>
/// `alma mcp` (doc, seção 7 Modo A): garante o serviço central em execução (inicialização sob
/// demanda) e ponteia o STDIO do Harness para o Streamable HTTP compartilhado.
/// stdout contém exclusivamente o protocolo JSON-RPC; qualquer diagnóstico vai para stderr.
/// </summary>
public static class McpCommand
{
    public static async Task<int> RunAsync(string[] args)
    {
        var endpoint = Environment.GetEnvironmentVariable("ALMA_MCP_ENDPOINT");

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseAddress)
            || (baseAddress.Scheme != "http" && baseAddress.Scheme != "https"))
        {
            baseAddress = new Uri("http://127.0.0.1:5054");
        }

        // Inicialização sob demanda + prontidão real; saída vai para stderr (stdout é protocolo).
        var manager = AlmaProcessManagerFactory.Create();
        var status = await manager.GetStatusAsync();

        if (status.State is not Alma.Contracts.AlmaServiceState.Running)
        {
            Console.Error.WriteLine($"alma mcp: serviço não está saudável ({status.State}); iniciando sob demanda...");
            status = await manager.StartAsync();

            if (status.State is not Alma.Contracts.AlmaServiceState.Running)
            {
                Console.Error.WriteLine($"alma mcp: falha ao preparar o serviço: {status.Detail}");
                return 1;
            }
        }

        Console.Error.WriteLine($"alma mcp: ponte ativa em {baseAddress} (sessão local; o serviço permanece após a desconexão).");

        await using var bridge = new McpStdioBridge(
            baseAddress,
            ensureServiceRunning: async cancellationToken =>
            {
                var current = await manager.GetStatusAsync(cancellationToken);
                if (current.State is not Alma.Contracts.AlmaServiceState.Running)
                {
                    Console.Error.WriteLine("alma mcp: serviço indisponível; tentando recuperação...");
                    var started = await manager.StartAsync(cancellationToken);
                    return started.State is Alma.Contracts.AlmaServiceState.Running;
                }

                return true;
            });

        return await bridge.RunAsync(Console.In, Console.Out, CancellationToken.None);
    }
}
