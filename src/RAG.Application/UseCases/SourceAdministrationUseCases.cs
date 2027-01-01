using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.ValueObjects;

namespace RAG.Application.UseCases;

/// <summary>
/// Revoga a autorização de uma fonte (doc, seção 12). A fonte revogada deixa de ser elegível
/// para ingestão e é filtrada da recuperação (filtros de fonte/estado aplicados no store).
/// </summary>
public sealed class RevokeSourceUseCase
{
    private readonly ISourceStore _sourceStore;

    public RevokeSourceUseCase(ISourceStore sourceStore) =>
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));

    /// <summary>Retorna <c>true</c> quando a fonte existia no escopo e foi revogada.</summary>
    public async Task<bool> ExecuteAsync(
        Guid sourceId,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var source = await _sourceStore.FindAsync(sourceId, scope, cancellationToken);

        if (source is null)
        {
            return false;
        }

        await _sourceStore.UpdateAsync(source.Revoke(), cancellationToken);
        return true;
    }
}

/// <summary>
/// Lista as fontes de um escopo para administração local (doc, seção 12).
/// Por padrão inclui também as revogadas, com seu estado visível na entidade.
/// </summary>
public sealed class ListSourcesUseCase
{
    private readonly ISourceStore _sourceStore;

    public ListSourcesUseCase(ISourceStore sourceStore) =>
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));

    public async Task<IReadOnlyList<Source>> ExecuteAsync(
        ProjectScope scope,
        bool onlyAuthorized = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return await _sourceStore.ListAsync(scope, onlyAuthorized, cancellationToken);
    }
}

/// <summary>
/// Remove uma fonte do escopo (doc, seção 12). Memórias, documentos e fragmentos derivados
/// NÃO são apagados: os derivados ficam órfãos e ocultos pelos filtros da recuperação,
/// preservando dados do usuário até pedido explícito de limpeza.
/// </summary>
public sealed class RemoveSourceUseCase
{
    private readonly ISourceStore _sourceStore;

    public RemoveSourceUseCase(ISourceStore sourceStore) =>
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));

    /// <summary>Retorna <c>true</c> quando a fonte existia no escopo e foi removida.</summary>
    public async Task<bool> ExecuteAsync(
        Guid sourceId,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var source = await _sourceStore.FindAsync(sourceId, scope, cancellationToken);

        if (source is null)
        {
            return false;
        }

        await _sourceStore.DeleteAsync(sourceId, scope, cancellationToken);
        return true;
    }
}
