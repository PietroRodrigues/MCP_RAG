namespace Alma.ProcessManager;

/// <summary>
/// Opções do gerenciador de processos do serviço ALMA.
/// </summary>
public sealed class AlmaServiceOptions
{
    /// <summary>Endpoint HTTP do serviço (loopback por padrão — doc, seção 11).</summary>
    public string HttpBaseAddress { get; init; } = "http://127.0.0.1:5054";

    /// <summary>Timeout de espera pelo health check na inicialização.</summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Timeout do encerramento gracioso antes do término forçado controlado.</summary>
    public TimeSpan StopTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Intervalo base do polling de prontidão (moderado — doc, seção 8).</summary>
    public TimeSpan ProbeInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Executável do serviço (Alma.Service.exe / dotnet + dll) resolvido pelo chamador.</summary>
    public string? ServiceExecutablePath { get; init; }

    /// <summary>Variáveis de ambiente adicionais repassadas ao processo do serviço.</summary>
    public IReadOnlyDictionary<string, string> EnvironmentVariables { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
