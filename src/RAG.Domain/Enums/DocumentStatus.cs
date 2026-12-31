namespace RAG.Domain.Enums;

/// <summary>Situação do documento no pipeline de ingestão.</summary>
public enum DocumentStatus
{
    /// <summary>Descoberto, aguardando processamento.</summary>
    Pending = 0,

    /// <summary>Processado e indexado com sucesso.</summary>
    Indexed = 1,

    /// <summary>Não encontrado na reconciliação periódica; índice ativo removido.</summary>
    Missing = 2,

    /// <summary>Falha de processamento registrada para nova tentativa.</summary>
    Failed = 3,
}
