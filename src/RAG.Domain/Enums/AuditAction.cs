namespace RAG.Domain.Enums;

/// <summary>Ações auditáveis do RAG (seção 11 do ArquiteturaBase).</summary>
public enum AuditAction
{
    /// <summary>Gravação de memória.</summary>
    MemorySave = 0,

    /// <summary>Atualização de memória.</summary>
    MemoryUpdate = 1,

    /// <summary>Exclusão lógica de memória.</summary>
    MemoryForget = 2,

    /// <summary>Vínculo entre memórias.</summary>
    MemoryLink = 3,

    /// <summary>Autorização de fonte local.</summary>
    SourceAuthorize = 4,

    /// <summary>Revogação de fonte local.</summary>
    SourceRevoke = 5,
}
