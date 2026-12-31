using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>Filtro de consulta do log de auditoria; o escopo é sempre obrigatório.</summary>
public sealed record AuditQuery
{
    /// <summary>Escopo autorizado da consulta.</summary>
    public required ProjectScope Scope { get; init; }

    public string? Actor { get; init; }

    public AuditAction? Action { get; init; }

    public AuditOutcome? Outcome { get; init; }

    /// <summary>Limite de registros; mais recentes primeiro.</summary>
    public int MaxResults { get; init; } = 50;
}
