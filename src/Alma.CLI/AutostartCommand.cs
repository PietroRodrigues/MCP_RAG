namespace Alma.CLI;

/// <summary>
/// Inicialização automática por Tarefa Agendada do Windows, por usuário e sem privilégios
/// administrativos (doc, seção 7 Modo B / preferência por instalação por usuário).
/// </summary>
public static class AutostartCommand
{
    public static int Run(string[] args)
    {
        var subcommand = args.FirstOrDefault()?.Trim().ToLowerInvariant();

        return subcommand switch
        {
            "enable" => Enable(),
            "disable" => Disable(),
            "status" => Status(),
            _ => Usage(),
        };
    }

    private static int Enable()
    {
        var trigger = ResolveTriggerCommand();

        if (trigger is null)
        {
            Console.Error.WriteLine("Executável do serviço não localizado. Execute 'alma install' primeiro.");
            return 1;
        }

        var (code, output) = ScheduledTask.Create(ScheduledTask.Service, trigger);

        if (code == 0)
        {
            Console.WriteLine("Inicialização automática habilitada (tarefa por usuário, no logon).");
            return 0;
        }

        Console.Error.WriteLine($"Falha ao habilitar autostart: {output.Trim()}");
        return 1;
    }

    private static int Disable()
    {
        var (code, _) = ScheduledTask.Delete(ScheduledTask.Service);

        if (code == 0)
        {
            Console.WriteLine("Inicialização automática desabilitada.");
            return 0;
        }

        Console.Error.WriteLine("Nenhuma tarefa de inicialização automática encontrada.");
        return 1;
    }

    private static int Status()
    {
        var exists = ScheduledTask.Exists(ScheduledTask.Service);

        if (exists is null)
        {
            Console.Error.WriteLine("Inicialização automática não é suportada nesta plataforma.");
            return 1;
        }

        Console.WriteLine(exists.Value
            ? "Inicialização automática: HABILITADA (tarefa por usuário no logon)."
            : "Inicialização automática: DESABILITADA.");

        return exists.Value ? 0 : 1;
    }

    /// <summary>Linha de comando executada pela tarefa, dependendo da forma do binário do serviço.</summary>
    private static string? ResolveTriggerCommand()
    {
        var executable = AlmaServiceLocator.ResolveExecutable();

        if (executable is null)
        {
            return null;
        }

        return executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? $"\"{executable}\""
            : $"dotnet \"{executable}\"";
    }

    private static int Usage()
    {
        Console.Error.WriteLine("Uso: alma autostart <enable|disable|status>");
        return 1;
    }
}
