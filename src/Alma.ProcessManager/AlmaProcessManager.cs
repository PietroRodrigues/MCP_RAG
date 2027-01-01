using System.Diagnostics;
using System.Text.Json;
using Alma.Contracts;

namespace Alma.ProcessManager;

/// <summary>
/// Ciclo de vida do serviço ALMA (doc, seção 6): inicialização idempotente, encerramento gracioso,
/// reinicialização, verificação de saúde real, identificação precisa do processo e detecção de
/// PIDs obsoletos. Encerramento forçado só ocorre após o timeout gracioso ser excedido.
/// </summary>
public sealed class AlmaProcessManager
{
    private readonly AlmaServiceOptions _options;
    private readonly PidFileStore _pidFile;
    private readonly ServiceHealthProbe _healthProbe;

    public AlmaProcessManager(
        AlmaServiceOptions? options = null,
        PidFileStore? pidFileStore = null,
        ServiceHealthProbe? healthProbe = null)
    {
        _options = options ?? new AlmaServiceOptions();
        _pidFile = pidFileStore ?? new PidFileStore(AlmaPaths.PidFilePath);
        _healthProbe = healthProbe ?? new ServiceHealthProbe();
    }

    /// <summary>
    /// Estado atual, refletindo o mundo real: PID persistido, processo vivo e health check HTTP.
    /// </summary>
    public async Task<AlmaServiceStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var pid = _pidFile.Read();

        if (pid is null)
        {
            return new AlmaServiceStatus(AlmaServiceState.Stopped, null, _options.HttpBaseAddress, null, null);
        }

        if (!IsAlive(pid.Value))
        {
            _pidFile.Clear();
            return new AlmaServiceStatus(AlmaServiceState.Stopped, null, _options.HttpBaseAddress, null, "PID obsoleto removido.");
        }

        var probe = await _healthProbe.ProbeAsync(_options.HttpBaseAddress, cancellationToken);

        if (probe.Healthy)
        {
            return new AlmaServiceStatus(AlmaServiceState.Running, pid, _options.HttpBaseAddress, probe.Version, null);
        }

        return new AlmaServiceStatus(
            AlmaServiceState.Degraded,
            pid,
            _options.HttpBaseAddress,
            null,
            $"Processo ativo sem health check: {probe.Detail}");
    }

    /// <summary>
    /// Inicia o serviço em background e aguarda a prontidão real (health + banco). Idempotente:
    /// executar novamente quando o serviço já está saudável não cria uma segunda instância.
    /// </summary>
    public async Task<AlmaServiceStatus> StartAsync(CancellationToken cancellationToken = default)
    {
        var current = await GetStatusAsync(cancellationToken);

        if (current.State is AlmaServiceState.Running)
        {
            return current with { Detail = "Serviço já em execução." };
        }

        if (current.State is AlmaServiceState.Degraded)
        {
            // Processo ativo sem resposta: não há como encerrá-lo graciosamente de forma confiável
            // (evento pode já ter sido consumido); termina forçadamente antes de novo start.
            await ForceStopAsync(current.ProcessId!.Value, cancellationToken);
            _pidFile.Clear();
        }

        var executable = _options.ServiceExecutablePath;

        if (string.IsNullOrWhiteSpace(executable))
        {
            return new AlmaServiceStatus(
                AlmaServiceState.Failed,
                null,
                _options.HttpBaseAddress,
                null,
                "ServiceExecutablePath não configurado.");
        }

        if (!File.Exists(executable))
        {
            return new AlmaServiceStatus(
                AlmaServiceState.Failed,
                null,
                _options.HttpBaseAddress,
                null,
                $"Executável do serviço não encontrado: {executable}");
        }

        AlmaPaths.EnsureRuntimeDirectories();

        var process = StartProcess(executable);

        if (process is null)
        {
            return new AlmaServiceStatus(
                AlmaServiceState.Failed,
                null,
                _options.HttpBaseAddress,
                null,
                "Falha ao iniciar o processo do serviço.");
        }

        _pidFile.Write(process.Id);

        var ready = await WaitForReadinessAsync(process, cancellationToken);

        if (ready.Healthy)
        {
            return new AlmaServiceStatus(
                AlmaServiceState.Running,
                process.Id,
                _options.HttpBaseAddress,
                ready.Version,
                null);
        }

        // Falhou a prontidão dentro do timeout: não deixa processo zumbi nem PID inconsistente.
        await ForceStopAsync(process.Id, cancellationToken);
        _pidFile.Clear();

        return new AlmaServiceStatus(
            AlmaServiceState.Failed,
            null,
            _options.HttpBaseAddress,
            null,
            $"Serviço não ficou pronto dentro de {_options.StartupTimeout.TotalSeconds:N0}s: {ready.Detail}");
    }

    /// <summary>
    /// Encerramento gracioso: sinaliza o evento de shutdown e aguarda o limite configurado.
    /// Somente após exceder o timeout o processo é finalizado (árvore completa), de forma
    /// controlada e direcionada ao PID exato do ALMA.
    /// </summary>
    public async Task<AlmaServiceStatus> StopAsync(CancellationToken cancellationToken = default)
    {
        var pid = _pidFile.Read();

        if (pid is null)
        {
            return new AlmaServiceStatus(AlmaServiceState.Stopped, null, _options.HttpBaseAddress, null, "Serviço já estava parado.");
        }

        if (!IsAlive(pid.Value))
        {
            _pidFile.Clear();
            return new AlmaServiceStatus(AlmaServiceState.Stopped, null, _options.HttpBaseAddress, null, "PID obsoleto removido.");
        }

        var stoppedGracefully = await RequestGracefulShutdownAsync(pid.Value, _options.StopTimeout, cancellationToken);

        if (!stoppedGracefully)
        {
            await ForceStopAsync(pid.Value, cancellationToken);
        }

        _pidFile.Clear();

        return new AlmaServiceStatus(
            AlmaServiceState.Stopped,
            null,
            _options.HttpBaseAddress,
            null,
            stoppedGracefully ? null : "Encerrado após timeout gracioso (finalização controlada).");
    }

    public async Task<AlmaServiceStatus> RestartAsync(CancellationToken cancellationToken = default)
    {
        await StopAsync(cancellationToken);
        return await StartAsync(cancellationToken);
    }

    private Process? StartProcess(string executable)
    {
        var workingDirectory = Path.GetDirectoryName(executable)!;

        // DLL do serviço é executada via host do .NET (não existe apphost .exe disponível).
        var isManagedDll = executable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

        var startInfo = new ProcessStartInfo
        {
            FileName = isManagedDll ? "dotnet" : executable,
            Arguments = isManagedDll ? $"\"{executable}\"" : string.Empty,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        startInfo.EnvironmentVariables[AlmaIpc.ShutdownEventEnvironmentVariable] = AlmaIpc.ShutdownEventName;
        startInfo.EnvironmentVariables["ASPNETCORE_URLS"] = _options.HttpBaseAddress;

        foreach (var (key, value) in _options.EnvironmentVariables)
        {
            startInfo.EnvironmentVariables[key] = value;
        }

        try
        {
            var process = Process.Start(startInfo);
            AttachLogCapture(process!);
            return process;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }

    private void AttachLogCapture(Process process)
    {
        var logPath = Path.Combine(AlmaPaths.LogsDirectory, $"service-{DateTime.UtcNow:yyyyMMdd}.log");

        process.OutputDataReceived += (_, args) => AppendLog(logPath, args.Data);
        process.ErrorDataReceived += (_, args) => AppendLog(logPath, args.Data);

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    private static void AppendLog(string logPath, string? line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return;
        }

        try
        {
            File.AppendAllText(logPath, $"{DateTime.UtcNow:O} {line}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Falha de log não pode derrubar o gerenciamento.
        }
    }

    private async Task<HealthProbeResult> WaitForReadinessAsync(Process process, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + _options.StartupTimeout;
        HealthProbeResult last = new(false, null, "aguardando primeira sonda");

        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited)
            {
                return new HealthProbeResult(false, null, $"processo encerrado com código {process.ExitCode}.");
            }

            last = await _healthProbe.ProbeAsync(_options.HttpBaseAddress, cancellationToken);

            if (last.Healthy)
            {
                return last;
            }

            await Task.Delay(_options.ProbeInterval, cancellationToken);
        }

        return last;
    }

    private async Task<bool> RequestGracefulShutdownAsync(int pid, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            // Eventos nomeados de IPC local são mecanismo Windows; em outras plataformas cai no encerramento controlado.
            return false;
        }

        try
        {
            using var shutdownEvent = EventWaitHandle.OpenExisting(AlmaIpc.ShutdownEventName);
            shutdownEvent.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // Evento inexistente: serviço antigo ou iniciado fora do ALMA — cai no encerramento forçado.
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            await process.WaitForExitAsync(new CancellationTokenSource(timeout).Token);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            // Processo saiu entre a checagem e o uso do PID.
            return true;
        }
    }

    private async Task ForceStopAsync(int pid, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is ArgumentException or System.ComponentModel.Win32Exception)
        {
            // Processo já não existe.
        }
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
