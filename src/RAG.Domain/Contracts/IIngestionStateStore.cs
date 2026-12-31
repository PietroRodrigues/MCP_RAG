using RAG.Domain.Entities;

namespace RAG.Domain.Contracts;

/// <summary>Persistência do estado de varredura das fontes locais.</summary>
public interface IIngestionStateStore
{
    Task<IngestionState?> FindAsync(Guid sourceId, CancellationToken cancellationToken = default);

    /// <summary>Grava o estado da fonte, substituindo o registro anterior (operação idempotente).</summary>
    Task SaveAsync(IngestionState state, CancellationToken cancellationToken = default);
}
