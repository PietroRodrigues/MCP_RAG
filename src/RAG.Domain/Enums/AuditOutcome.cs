namespace RAG.Domain.Enums;

/// <summary>Resultado de uma ação auditada.</summary>
public enum AuditOutcome
{
    /// <summary>Operação concluída com sucesso.</summary>
    Success = 0,

    /// <summary>Operação concluída com falha registrada.</summary>
    Failure = 1,

    /// <summary>Operação negada por autorização.</summary>
    Denied = 2,
}
