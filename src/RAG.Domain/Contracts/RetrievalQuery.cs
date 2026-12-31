using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>Consulta de recuperação textual/semântica, com escopo obrigatório e limite de resultados.</summary>
public sealed record RetrievalQuery
{
    /// <summary>Texto consultado pelo Harness.</summary>
    public required string Text { get; init; }

    /// <summary>Escopo autorizado da consulta.</summary>
    public required ProjectScope Scope { get; init; }

    /// <summary>Categoria de memória aplicável, quando a busca for de memórias.</summary>
    public MemoryCategory? Category { get; init; }

    /// <summary>
    /// Estado de memória aplicável, quando a busca for de memórias. Sem valor, memórias descartadas
    /// são excluídas do resultado.
    /// </summary>
    public MemoryStatus? Status { get; init; }

    /// <summary>Limite de resultados; o teto rígido é definido pela configuração de recuperação.</summary>
    public int MaxResults { get; init; } = 10;

    /// <summary>Confiança mínima aceita no resultado.</summary>
    public double MinConfidence { get; init; }
}
