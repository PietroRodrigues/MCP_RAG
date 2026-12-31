using RAG.Domain.Entities;

namespace RAG.Domain.Contracts;

/// <summary>
/// Consulta do log de auditoria. As gravações ocorrem dentro das transações das próprias
/// operações (detalhe da camada de persistência), garantindo que auditoria e alteração
/// sejam atômicas (seção 11 do ArquiteturaBase).
/// </summary>
public interface IAuditStore
{
    Task<IReadOnlyList<AuditEntry>> QueryAsync(AuditQuery query, CancellationToken cancellationToken = default);
}
