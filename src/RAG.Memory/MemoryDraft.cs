using RAG.Domain.Enums;

namespace RAG.Memory;

/// <summary>Candidato a memória submetido ao pipeline de evolução.</summary>
public sealed record MemoryDraft(
    string Content,
    MemoryCategory? Category,
    Provenance Provenance,
    double Importance = 0.5,
    double? Confidence = null,
    string Actor = "agente");

/// <summary>Resultado do processamento de um candidato a memória.</summary>
public enum MemoryProcessingResult
{
    /// <summary>Memória persistida e vigente.</summary>
    Persisted = 0,

    /// <summary>Persistida aguardando revisão (confiança baixa ou vínculo de relacionamento).</summary>
    PendingReview = 1,

    /// <summary>Duplicata consolidada em memória existente, sem criar novo registro.</summary>
    Consolidated = 2,

    /// <summary>Conteúdo existente atualizado por evidência mais confiável.</summary>
    Updated = 3,

    /// <summary>Conteúdo rejeitado pelo filtro de irrelevância.</summary>
    Rejected = 4,
}

/// <summary>Relatório do processamento, com o motivo explícito quando algo não foi persistido.</summary>
public sealed record MemoryProcessingOutcome(
    MemoryProcessingResult Result,
    Guid? MemoryId,
    MemoryCategory? Category,
    string? Reason);
