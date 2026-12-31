using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.Memory;

/// <summary>
/// Pipeline de evolução da memória (seção 5 do ArquiteturaBase): filtro de irrelevância,
/// classificação, avaliação de confiança, detecção de duplicidade e relacionamento,
/// consolidação auditável e envio para revisão quando não há evidência suficiente.
/// </summary>
public sealed class MemoryPipeline
{
    private readonly IMemoryStore _memoryStore;
    private readonly IRetrievalStore _retrievalStore;
    private readonly IIdGenerator _idGenerator;
    private readonly IClock _clock;
    private readonly MemoryPipelineOptions _options;

    public MemoryPipeline(
        IMemoryStore memoryStore,
        IRetrievalStore retrievalStore,
        IIdGenerator idGenerator,
        IClock clock,
        MemoryPipelineOptions? options = null)
    {
        _memoryStore = memoryStore ?? throw new ArgumentNullException(nameof(memoryStore));
        _retrievalStore = retrievalStore ?? throw new ArgumentNullException(nameof(retrievalStore));
        _idGenerator = idGenerator ?? throw new ArgumentNullException(nameof(idGenerator));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? MemoryPipelineOptions.Default;
    }

    /// <summary>Processa um candidato a memória dentro do escopo informado.</summary>
    public async Task<MemoryProcessingOutcome> ProcessAsync(
        MemoryDraft draft,
        ProjectScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Actor);

        var content = draft.Content?.Trim() ?? string.Empty;

        if (content.Length < _options.MinimumContentLength)
        {
            return new MemoryProcessingOutcome(
                MemoryProcessingResult.Rejected,
                null,
                null,
                $"Conteúdo abaixo do tamanho mínimo de {_options.MinimumContentLength} caracteres.");
        }

        if (!IsWithinUnitRange(draft.Confidence ?? 0.6) || !IsWithinUnitRange(draft.Importance))
        {
            return new MemoryProcessingOutcome(
                MemoryProcessingResult.Rejected,
                null,
                null,
                "Confiança e importância devem estar entre 0 e 1.");
        }

        var category = MemoryClassifier.Classify(content, draft.Category);
        var confidence = draft.Confidence ?? (MemoryClassifier.IsInferred(content, draft.Category) ? 0.6 : 0.9);

        var similar = await FindMostSimilarAsync(content, category, scope, cancellationToken);

        if (similar.Memory is not null && similar.Similarity >= _options.DuplicateThreshold)
        {
            return await ConsolidateAsync(similar.Memory, content, confidence, scope, draft.Actor, cancellationToken);
        }

        var memory = MemoryEntity.Create(
                _idGenerator.NewId(),
                category,
                content,
                scope,
                draft.Provenance,
                confidence,
                draft.Importance,
                _clock.UtcNow,
                MemoryStatus.Candidate)
            .TransitionTo(MemoryStatus.Classified, _clock.UtcNow);

        var requiresReview = confidence < _options.MinimumConfidenceForActive
                             || (similar.Memory is not null && similar.Similarity >= _options.RelatedThreshold);

        memory = memory.TransitionTo(requiresReview ? MemoryStatus.PendingReview : MemoryStatus.Active, _clock.UtcNow);

        await _memoryStore.AddAsync(memory, draft.Actor, cancellationToken: cancellationToken);

        if (requiresReview && similar.Memory is not null)
        {
            await _memoryStore.AddLinkAsync(memory.Id, similar.Memory.MemoryId, MemoryLinkKind.Related, scope, cancellationToken);
        }

        return new MemoryProcessingOutcome(
            requiresReview ? MemoryProcessingResult.PendingReview : MemoryProcessingResult.Persisted,
            memory.Id,
            category,
            requiresReview
                ? "Confiança abaixo do limite ou conteúdo relacionado a memória existente; enviado para revisão."
                : null);
    }

    private async Task<(RetrievedMemory? Memory, double Similarity)> FindMostSimilarAsync(
        string content,
        MemoryCategory category,
        ProjectScope scope,
        CancellationToken cancellationToken)
    {
        var candidates = await _retrievalStore.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = content,
            Scope = scope,
            Category = category,
            MaxResults = _options.RecallDepth,
        }, cancellationToken);

        var best = candidates
            .Select(candidate => (Memory: candidate, Similarity: TextSimilarity.Jaccard(candidate.Content, content)))
            .OrderByDescending(candidate => candidate.Similarity)
            .FirstOrDefault();

        return best.Memory is null ? (null, 0d) : (best.Memory, best.Similarity);
    }

    private async Task<MemoryProcessingOutcome> ConsolidateAsync(
        RetrievedMemory existing,
        string content,
        double confidence,
        ProjectScope scope,
        string actor,
        CancellationToken cancellationToken)
    {
        if (confidence <= existing.Confidence)
        {
            return new MemoryProcessingOutcome(
                MemoryProcessingResult.Consolidated,
                existing.MemoryId,
                existing.Category,
                "Duplicata consolidada: a memória vigente possui confiança igual ou superior.");
        }

        var current = await _memoryStore.FindAsync(existing.MemoryId, scope, cancellationToken);

        if (current is null)
        {
            return new MemoryProcessingOutcome(
                MemoryProcessingResult.Consolidated,
                existing.MemoryId,
                existing.Category,
                "Duplicata não mais visível no escopo informado.");
        }

        var updated = current.UpdateContent(content, confidence, _clock.UtcNow);

        await _memoryStore.UpdateAsync(updated, actor, "consolidação de duplicata com maior confiança", cancellationToken);

        return new MemoryProcessingOutcome(MemoryProcessingResult.Updated, updated.Id, updated.Category, null);
    }

    private static bool IsWithinUnitRange(double value) => !double.IsNaN(value) && value is >= 0d and <= 1d;
}
