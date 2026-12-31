namespace RAG.Domain.Contracts;

/// <summary>
/// Recuperação de fragmentos e memórias. A indexação não pertence a este contrato:
/// os fragmentos são persistidos por <see cref="IDocumentStore"/> e o índice lexical é mantido
/// por gatilhos FTS5, evitando duas escritas para o mesmo dado (ADR-0002 e ADR-0008).
/// </summary>
public interface IRetrievalStore
{
    Task<IReadOnlyList<RetrievedChunk>> SearchChunksAsync(RetrievalQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RetrievedMemory>> SearchMemoriesAsync(RetrievalQuery query, CancellationToken cancellationToken = default);
}
