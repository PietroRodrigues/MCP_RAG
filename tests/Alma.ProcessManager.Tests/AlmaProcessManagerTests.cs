using Alma.Contracts;

namespace Alma.ProcessManager.Tests;

public class AlmaProcessManagerTests
{
    private static string TemporaryPidPath()
        => Path.Combine(Path.GetTempPath(), "alma-pm-tests-" + Guid.NewGuid().ToString("N"));

    private static string TemporaryRuntimeDirectory()
        => Path.Combine(Path.GetTempPath(), "alma-pm-runtime-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetStatusAsync_sem_pid_persistido_retorna_Stopped()
    {
        using var probe = new ServiceHealthProbe();
        var manager = new AlmaProcessManager(
            new AlmaServiceOptions(),
            new PidFileStore(TemporaryPidPath()),
            probe);

        var status = await manager.GetStatusAsync();

        Assert.Equal(AlmaServiceState.Stopped, status.State);
        Assert.Null(status.ProcessId);
    }

    [Fact]
    public async Task GetStatusAsync_com_pid_obsoleto_limpa_arquivo_e_retorna_Stopped()
    {
        var pidPath = TemporaryPidPath();
        using var probe = new ServiceHealthProbe();
        var manager = new AlmaProcessManager(
            new AlmaServiceOptions(),
            new PidFileStore(pidPath),
            probe);

        // PID praticamente improvável de existir na faixa reservada do Windows.
        File.WriteAllText(pidPath, "999999999");

        var status = await manager.GetStatusAsync();

        Assert.Equal(AlmaServiceState.Stopped, status.State);
        Assert.Null(status.ProcessId);
        Assert.False(File.Exists(pidPath));
    }

    [Fact]
    public async Task StartAsync_sem_executavel_configurado_retorna_Failed()
    {
        var pidPath = TemporaryPidPath();
        using var probe = new ServiceHealthProbe();
        var manager = new AlmaProcessManager(
            new AlmaServiceOptions(),
            new PidFileStore(pidPath),
            probe);

        var status = await manager.StartAsync();

        Assert.Equal(AlmaServiceState.Failed, status.State);
        Assert.Contains("ServiceExecutablePath", status.Detail, StringComparison.Ordinal);
        Assert.False(File.Exists(pidPath));
    }

    [Fact]
    public async Task StartAsync_com_executavel_inexistente_retorna_Failed_sem_pid()
    {
        var pidPath = TemporaryPidPath();
        var runtime = TemporaryRuntimeDirectory();
        using var probe = new ServiceHealthProbe();
        var options = new AlmaServiceOptions
        {
            ServiceExecutablePath = Path.Combine(runtime, "nao-existe.exe"),
            StartupTimeout = TimeSpan.FromSeconds(2),
        };
        var manager = new AlmaProcessManager(options, new PidFileStore(pidPath), probe);

        var status = await manager.StartAsync();

        Assert.Equal(AlmaServiceState.Failed, status.State);
        Assert.Contains("não encontrado", status.Detail, StringComparison.Ordinal);
        Assert.False(File.Exists(pidPath));
    }

    [Fact]
    public async Task StopAsync_sem_instancia_eh_idempotente()
    {
        var pidPath = TemporaryPidPath();
        using var probe = new ServiceHealthProbe();
        var manager = new AlmaProcessManager(
            new AlmaServiceOptions(),
            new PidFileStore(pidPath),
            probe);

        var status = await manager.StopAsync();

        Assert.Equal(AlmaServiceState.Stopped, status.State);
        Assert.Contains("já estava parado", status.Detail, StringComparison.Ordinal);
    }
}
