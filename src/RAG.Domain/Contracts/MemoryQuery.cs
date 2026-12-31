using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>Filtro de consulta de memórias; o escopo é sempre obrigatório (seção 11 do ArquiteturaBase).</summary>
public sealed record MemoryQuery
{
    /// <summary>Escopo autorizado da consulta.</summary>
    public required ProjectScope Scope { get; init; }

    public MemoryCategory? Category { get; init; }

    public MemoryStatus? Status { get; init; }

    /// <summary>Confiança mínima aceita no resultado.</summary>
    public double MinConfidence { get; init; }

    /// <summary>Limite de resultados; o teto rígido é definido pela configuração de recuperação.</summary>
    public int MaxResults { get; init; } = 10;
}
