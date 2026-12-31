using RAG.Domain.Contracts;
using RAG.Domain.ValueObjects;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.Application.UseCases;

/// <summary>
/// Caso de uso de atualização: localiza a memória no escopo autorizado, aplica a alteração
/// com validação de domínio e grava a nova versão do histórico.
/// </summary>
public sealed class UpdateMemoryUseCase
{
    private readonly IMemoryStore _memoryStore;
    private readonly IClock _clock;

    public UpdateMemoryUseCase(IMemoryStore memoryStore, IClock clock)
    {
        _memoryStore = memoryStore ?? throw new ArgumentNullException(nameof(memoryStore));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>Retorna a memória atualizada, ou <c>null</c> quando não existe no escopo informado.</summary>
    public async Task<MemoryEntity?> ExecuteAsync(
        Guid memoryId,
        string content,
        double confidence,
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
            return null;
        }

        var updated = memory.UpdateContent(content, confidence, _clock.UtcNow);

        await _memoryStore.UpdateAsync(updated, actor, reason, cancellationToken);

        return updated;
    }
}
