using Alma.Contracts;
using Alma.ProcessManager;

namespace Alma.CLI;

/// <summary>
/// CLI global `alma` (doc, seção 9). Dispatcher simples sem dependências externas.
/// </summary>
public static class CliApplication
{
    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0)
        {
            return await PrintSummaryAsync();
        }

        var command = args[0].Trim().ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        try
        {
            return command switch
            {
                "start" => await ServiceCommands.StartAsync(),
                "stop" => await ServiceCommands.StopAsync(),
                "restart" => await ServiceCommands.RestartAsync(),
                "status" => await ServiceCommands.StatusAsync(),
                "logs" => LogsCommand.Run(rest),
                "doctor" => await DoctorCommand.RunAsync(),
                "version" => PrintVersion(),
                "mcp" => await McpCommand.RunAsync(rest),
                "credential" => await CredentialCommands.RunAsync(rest),
                "network" => await NetworkCommands.RunAsync(rest),
                "source" => await SourceCommands.RunAsync(rest),
                "autostart" => AutostartCommand.Run(rest),
                "install" => await InstallCommands.InstallAsync(),
                "uninstall" => await InstallCommands.UninstallAsync(rest),
                "update" => await InstallCommands.UpdateAsync(),
                "config" => PrintConfigHelp(),
                _ => PrintUnknown(command),
            };
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"ERRO: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> PrintSummaryAsync()
    {
        var status = await AlmaProcessManagerFactory.Create().GetStatusAsync();
        var stateLabel = status.State switch
        {
            AlmaServiceState.Running => "Em execução",
            AlmaServiceState.Starting => "Inicializando",
            AlmaServiceState.Degraded => "Em recuperação",
            AlmaServiceState.Failed => "Com falha",
            _ => "Parado",
        };

        Console.WriteLine("ALMA — Memória Persistente");
        Console.WriteLine();
        Console.WriteLine($"Status:     {stateLabel}");
        Console.WriteLine($"Versão:     {status.Version ?? PrintVersionText()}");
        Console.WriteLine($"Transporte: Streamable HTTP");
        Console.WriteLine($"Endpoint:   {status.Endpoint ?? "—"}");
        if (status.Detail is not null)
        {
            Console.WriteLine($"Detalhe:    {status.Detail}");
        }
        Console.WriteLine();
        Console.WriteLine("Comandos:");
        Console.WriteLine("  start       Iniciar serviço");
        Console.WriteLine("  stop        Encerrar serviço");
        Console.WriteLine("  restart     Reiniciar serviço");
        Console.WriteLine("  status      Consultar estado");
        Console.WriteLine("  logs        Consultar registros");
        Console.WriteLine("  doctor      Diagnosticar instalação");
        Console.WriteLine("  mcp         Conectar via STDIO (ponte para o serviço HTTP)");
        Console.WriteLine("  source      Administrar fontes locais");
        Console.WriteLine("  autostart   Configurar inicialização automática");
        Console.WriteLine("  credential  Emitir/gerenciar credenciais por Harness");
        Console.WriteLine("  network     Acesso em rede local (status/enable/disable)");
        Console.WriteLine("  install     Instalar para o usuário");
        Console.WriteLine("  update      Atualizar instalação");
        Console.WriteLine("  uninstall   Remover instalação");
        Console.WriteLine("  version     Mostrar versão");
        return 0;
    }

    private static int PrintUnknown(string command)
    {
        Console.Error.WriteLine($"Comando desconhecido: '{command}'. Execute 'alma' para ajuda.");
        return 1;
    }

    private static int PrintConfigHelp()
    {
        Console.WriteLine("Configuração atual do serviço (appsettings.json do executável instalado).");
        Console.WriteLine("Seções principais: Rag:Transport, Rag:McpEndpoint, Rag:Authentication, Rag:Authorization.");
        return 0;
    }

    private static int PrintVersion()
    {
        Console.WriteLine(PrintVersionText());
        return 0;
    }

    private static string PrintVersionText() =>
        typeof(CliApplication).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
