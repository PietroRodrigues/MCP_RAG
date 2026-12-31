namespace RAG.Domain.Enums;

/// <summary>Estados do ciclo de vida da memória (seção 5 do ArquiteturaBase).</summary>
public enum MemoryStatus
{
    /// <summary>Informação candidata, ainda não classificada.</summary>
    Candidate = 0,

    /// <summary>Classificada por categoria e importância.</summary>
    Classified = 1,

    /// <summary>Consolidada com informações relacionadas.</summary>
    Consolidated = 2,

    /// <summary>Aguardando aprovação por conflito, sensibilidade ou baixa confiança.</summary>
    PendingReview = 3,

    /// <summary>Vigente e disponível para recuperação.</summary>
    Active = 4,

    /// <summary>Substituída por memória mais recente; mantida para histórico.</summary>
    Superseded = 5,

    /// <summary>Descartada (exclusão lógica); preservada para auditoria e reversão.</summary>
    Discarded = 6,
}
