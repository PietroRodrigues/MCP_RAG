using Alma.Contracts;
using Alma.ProcessManager;

namespace Alma.CLI;

/// <summary>Comandos de ciclo de vida do serviço: start/stop/restart/status.</summary>
public static class ServiceCommands
{
    public static async Task<int> StartAsync()
    {
        Console.WriteLine("Iniciando serviço ALMA...");
        var status = await AlmaProcessManagerFactory.Create().StartAsync();

        return Report(status, successState: AlmaServiceState.Running);
    }

    public static async Task<int> StopAsync()
    {
        Console.WriteLine("Encerrando serviço ALMA...");
        var status = await AlmaProcessManagerFactory.Create().StopAsync();

        return Report(status, successState: AlmaServiceState.Stopped);
    }

    public static async Task<int> RestartAsync()
    {
        Console.WriteLine("Reiniciando serviço ALMA...");
        var status = await AlmaProcessManagerFactory.Create().RestartAsync();

        return Report(status, successState: AlmaServiceState.Running);
    }

    public static async Task<int> StatusAsync()
    {
        var status = await AlmaProcessManagerFactory.Create().GetStatusAsync();
        return Report(status, successState: null);
    }

    private static int Report(AlmaServiceStatus status, AlmaServiceState? successState)
    {
        if (successState is null || status.State == successState)
        {
            Console.WriteLine(StateLine(status));
            return 0;
        }

        Console.Error.WriteLine(StateLine(status));
        return 1;
    }

    private static string StateLine(AlmaServiceStatus status)
    {
        var detail = status.Detail is null ? string.Empty : $" ({status.Detail})";
        return $"Estado: {status.State} | PID: {status.ProcessId?.ToString() ?? "—"} | Endpoint: {status.Endpoint ?? "—"}{detail}";
    }
}
