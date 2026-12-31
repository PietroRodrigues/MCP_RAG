using RAG.Domain.Enums;

namespace RAG.Domain.Entities;

/// <summary>
/// Registro de auditoria de uma operação sensível. O identificador numérico é detalhe de
/// armazenamento e não faz parte do contrato de domínio.
/// </summary>
public sealed record AuditEntry(
    DateTimeOffset OccurredAt,
    string Actor,
    AuditAction Action,
    string Scope,
    string? EntityId,
    AuditOutcome Outcome,
    string? Detail);
