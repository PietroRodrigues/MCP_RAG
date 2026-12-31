using RAG.Domain.Contracts;
using RAG.Domain.ValueObjects;

namespace RAG.Application.UseCases;

/// <summary>
/// Caso de uso de exclusão lógica: preserva o histórico em <c>memory_versions</c> e registra
/// o motivo no histórico, atendendo ao requisito de não permitir perda silenciosa de memória.
/// </summary>
public sealed class ForgetMemoryUseCase
{
    private readonly IMemoryStore _memoryStore;

    public ForgetMemoryUseCase(IMemoryStore memoryStore) =>
        _memoryStore = memoryStore ?? throw new ArgumentNullException(nameof(memoryStore));

    /// <summary>Retorna <c>true</c> quando a memória existia no escopo e foi descartada.</summary>
    public async Task<bool> ExecuteAsync(
        Guid memoryId,
        ProjectScope scope,
        string actor,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        var memory = await _memoryStore.FindAsync(memoryId, scope, cancellationToken);

        if (memory is null)
        {
            return false;
        }

        await _memoryStore.RemoveAsync(memoryId, scope, actor, reason ?? "exclusão solicitada", cancellationToken);

        return true;
    }
}
