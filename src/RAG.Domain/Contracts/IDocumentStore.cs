using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Domain.Contracts;

/// <summary>
/// Persistência de documentos e fragmentos. O escopo é resolvido pela fonte de origem
/// (<c>documents.source_id</c> → <c>sources.scope</c>), garantindo isolamento por projeto.
/// </summary>
public interface IDocumentStore
{
    Task<Document?> FindAsync(Guid documentId, ProjectScope scope, CancellationToken cancellationToken = default);

    /// <summary>Localiza documento pela fonte e pelo caminho relativo, base do reprocessamento incremental.</summary>
    Task<Document?> FindByPathAsync(Guid sourceId, string relativePath, ProjectScope scope, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Document>> ListAsync(ProjectScope scope, DocumentStatus? status = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Chunk>> GetChunksAsync(Guid documentId, CancellationToken cancellationToken = default);

    Task AddAsync(Document document, CancellationToken cancellationToken = default);

    Task UpdateAsync(Document document, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra o documento e substitui integralmente seus fragmentos em uma única transação,
    /// mantendo a sincronização do índice lexical (gatilhos FTS5) e a rastreabilidade até a fonte.
    /// </summary>
    Task IndexDocumentAsync(Document document, IReadOnlyList<Chunk> chunks, CancellationToken cancellationToken = default);
}
