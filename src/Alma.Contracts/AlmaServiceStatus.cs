namespace Alma.Contracts;

/// <summary>Estado observável do serviço ALMA.</summary>
public enum AlmaServiceState
{
    /// <summary>Nenhuma instância em execução.</summary>
    Stopped = 0,

    /// <summary>Processo iniciado, aguardando prontidão do health/MCP.</summary>
    Starting = 1,

    /// <summary>Saudável: health check e endpoint MCP disponíveis.</summary>
    Running = 2,

    /// <summary>Processo ativo, mas health check não responde (em recuperação ou travado).</summary>
    Degraded = 3,

    /// <summary>Falha permanente registrada (ex.: processo encerrado de forma inesperada).</summary>
    Failed = 4,
}

/// <summary>
/// Foto do estado real do serviço, obtida por verificação de processo + health check HTTP.
/// Um processo ativo sozinho NÃO é prova de serviço funcional.
/// </summary>
public sealed record AlmaServiceStatus(
    AlmaServiceState State,
    int? ProcessId,
    string? Endpoint,
    string? Version,
    string? Detail);
