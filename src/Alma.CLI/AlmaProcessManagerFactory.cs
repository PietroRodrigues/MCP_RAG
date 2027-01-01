using Alma.Contracts;
using Alma.ProcessManager;

namespace Alma.CLI;

/// <summary>Fábrica do gerenciador de processos com opções resolvidas do ambiente.</summary>
public static class AlmaProcessManagerFactory
{
    public static AlmaProcessManager Create()
    {
        var executable = AlmaServiceLocator.ResolveExecutable();

        var options = new AlmaServiceOptions
        {
            ServiceExecutablePath = executable,
        };

        return new AlmaProcessManager(options);
    }
}
