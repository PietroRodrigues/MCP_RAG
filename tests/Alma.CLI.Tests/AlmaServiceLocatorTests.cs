using Alma.ProcessManager;

namespace Alma.CLI.Tests;

public class AlmaServiceLocatorTests
{
    [Fact]
    public void ResolveExecutable_localiza_o_servico_no_repositorio_de_desenvolvimento()
    {
        var resolved = AlmaServiceLocator.ResolveExecutable();

        Assert.NotNull(resolved);
        Assert.Contains("Alma.Service", resolved, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(resolved));
    }
}
