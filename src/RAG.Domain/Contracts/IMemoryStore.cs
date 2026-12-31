using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>
/// Persistência de memórias e do seu histórico. Toda operação recebe o escopo autorizado,
/// e cada escrita gera entrada em <see cref="MemoryVersion"/> dentro da mesma transação,
/// garantindo auditoria e reversão (seção 5 do ArquiteturaBase).
/// </summary>
public interface IMemoryStore
{
    Task<Memory?> FindAsync(Guid id, ProjectScope scope, CancellationToken cancellationToken = default);

    /// <summary>Consulta memórias do escopo informado; por padrão exclui as descartadas.</summary>
    Task<IReadOnlyList<Memory>> QueryAsync(MemoryQuery query, CancellationToken cancellationToken = default);

    /// <summary>Cria a memória e registra a primeira versão do histórico.</summary>
    Task AddAsync(Memory memory, string actor, string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>Atualiza a memória e registra a nova versão do histórico, em uma única transação.</summary>
    Task UpdateAsync(Memory memory, string actor, string? reason = null, CancellationToken cancellationToken = default);

    /// <summary>Exclusão lógica (estado <see cref="Enums.MemoryStatus.Discarded"/>), preservando o histórico.</summary>
    Task RemoveAsync(Guid id, ProjectScope scope, string actor, string? reason = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemoryVersion>> GetVersionsAsync(Guid memoryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra vínculo entre memórias. Ambas devem existir e pertencer ao escopo informado;
    /// vínculo duplicado é ignorado (operação idempotente).
    /// </summary>
    Task AddLinkAsync(Guid memoryId, Guid relatedMemoryId, MemoryLinkKind kind, ProjectScope scope, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemoryLink>> GetLinksAsync(Guid memoryId, ProjectScope scope, CancellationToken cancellationToken = default);
}
