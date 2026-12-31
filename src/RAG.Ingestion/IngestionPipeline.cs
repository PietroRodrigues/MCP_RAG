using System.Security.Cryptography;
using System.Text;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;

namespace RAG.Ingestion;

/// <summary>
/// Pipeline de ingestão de fontes locais (seção 6 do ArquiteturaBase): descoberta, validação de caminho,
/// extração, normalização, identificação de tipo, fragmentação e registro com rastreabilidade e hash
/// para reprocessamento incremental. A indexação vetorial pertence à etapa seguinte.
/// </summary>
public sealed class IngestionPipeline
{
    private readonly ISourceStore _sourceStore;
    private readonly IDocumentStore _documentStore;
    private readonly IIdGenerator _idGenerator;
    private readonly IClock _clock;
    private readonly IEmbeddingProvider _embeddingProvider;
    private readonly ChunkingPolicy _chunkingPolicy;

    public IngestionPipeline(
        ISourceStore sourceStore,
        IDocumentStore documentStore,
        IIdGenerator idGenerator,
        IClock clock,
        IEmbeddingProvider embeddingProvider,
        ChunkingPolicy? chunkingPolicy = null)
    {
        _sourceStore = sourceStore ?? throw new ArgumentNullException(nameof(sourceStore));
        _documentStore = documentStore ?? throw new ArgumentNullException(nameof(documentStore));
        _idGenerator = idGenerator ?? throw new ArgumentNullException(nameof(idGenerator));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _embeddingProvider = embeddingProvider ?? throw new ArgumentNullException(nameof(embeddingProvider));
        _chunkingPolicy = chunkingPolicy ?? ChunkingPolicy.Default;
    }

    /// <summary>Executa a ingestão das fontes autorizadas do escopo informado.</summary>
    public async Task<IngestionReport> RunAsync(ProjectScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var sources = await _sourceStore.ListAsync(scope, onlyAuthorized: true, cancellationToken);

        var processedSourceIds = new HashSet<Guid>();
        var discovered = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<IngestionFailure>();

        var created = 0;
        var updated = 0;
        var unchanged = 0;
        var failed = 0;

        foreach (var source in sources)
        {
            processedSourceIds.Add(source.Id);

            IReadOnlyList<string> files;

            try
            {
                files = Directory.EnumerateFiles(source.RootPath, "*", SearchOption.AllDirectories).ToList();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failed++;
                failures.Add(new IngestionFailure(source.RootPath, null, exception.Message));
                continue;
            }

            foreach (var filePath in files)
            {
                var relativePath = Path.GetRelativePath(source.RootPath, filePath);

                if (!SourcePathGuard.TryResolve(source.RootPath, relativePath, out _, out var rejectionReason))
                {
                    failed++;
                    failures.Add(new IngestionFailure(source.RootPath, relativePath, rejectionReason ?? "Caminho rejeitado."));
                    continue;
                }

                discovered.Add(BuildKey(source.Id, relativePath));

                try
                {
                    var result = await ProcessFileAsync(source, relativePath, filePath, scope, cancellationToken);

                    switch (result.Outcome)
                    {
                        case FileOutcome.Created:
                            created++;
                            break;
                        case FileOutcome.Updated:
                            updated++;
                            break;
                        case FileOutcome.Unchanged:
                            unchanged++;
                            break;
                        default:
                            failed++;
                            failures.Add(new IngestionFailure(source.RootPath, relativePath, result.Reason ?? "Falha de processamento."));
                            break;
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Domain.Exceptions.DomainRuleException)
                {
                    failed++;
                    failures.Add(new IngestionFailure(source.RootPath, relativePath, exception.Message));
                }
            }
        }

        var missing = await MarkMissingDocumentsAsync(scope, processedSourceIds, discovered, cancellationToken);

        return new IngestionReport(sources.Count, created, updated, unchanged, missing, failed, failures);
    }

    private async Task<FileProcessingResult> ProcessFileAsync(
        Source source,
        string relativePath,
        string absolutePath,
        ProjectScope scope,
        CancellationToken cancellationToken)
    {
        var kind = DocumentKindDetector.Detect(absolutePath);
        var contentHash = await ComputeHashAsync(absolutePath, cancellationToken);
        var existing = await _documentStore.FindByPathAsync(source.Id, relativePath, scope, cancellationToken);

        if (kind == DocumentKind.Unknown)
        {
            var candidate = existing ?? Document.Create(_idGenerator.NewId(), source.Id, relativePath, kind, contentHash, _clock.UtcNow);
            var unsupported = candidate.MarkFailed("Tipo de documento não suportado.", _clock.UtcNow);

            if (existing is null)
            {
                await _documentStore.AddAsync(unsupported, cancellationToken);
            }
            else
            {
                await _documentStore.UpdateAsync(unsupported, cancellationToken);
            }

            return new FileProcessingResult(FileOutcome.Failed, "Tipo de documento não suportado.");
        }

        if (existing is not null
            && existing.Status == DocumentStatus.Indexed
            && string.Equals(existing.ContentHash, contentHash, StringComparison.Ordinal))
        {
            return new FileProcessingResult(FileOutcome.Unchanged, null);
        }

        var rawText = await File.ReadAllTextAsync(absolutePath, Encoding.UTF8, cancellationToken);
        var normalized = TextNormalizer.Normalize(rawText);
        var chunkTexts = TextChunker.Chunk(normalized, _chunkingPolicy);

        var documentId = existing?.Id ?? _idGenerator.NewId();

        // Reaproveita vetores de fragmentos cujo texto não mudou, evitando recálculo desnecessário.
        var embeddings = await LoadReusableEmbeddingsAsync(existing, cancellationToken);

        var chunks = new List<Chunk>(chunkTexts.Count);
        for (var index = 0; index < chunkTexts.Count; index++)
        {
            var embedding = await ResolveEmbeddingAsync(chunkTexts[index], embeddings, cancellationToken);

            chunks.Add(Chunk.Create(_idGenerator.NewId(), documentId, index, chunkTexts[index], _clock.UtcNow)
                .WithEmbedding(embedding, _clock.UtcNow));
        }

        var document = existing is null
            ? Document.Create(documentId, source.Id, relativePath, kind, contentHash, _clock.UtcNow)
            : existing;

        await _documentStore.IndexDocumentAsync(document.MarkIndexed(chunks.Count, _clock.UtcNow), chunks, cancellationToken);

        return new FileProcessingResult(existing is null ? FileOutcome.Created : FileOutcome.Updated, null);
    }

    private async Task<Dictionary<string, ReadOnlyMemory<float>>> LoadReusableEmbeddingsAsync(
        Document? existing,
        CancellationToken cancellationToken)
    {
        var embeddings = new Dictionary<string, ReadOnlyMemory<float>>(StringComparer.Ordinal);

        if (existing is null)
        {
            return embeddings;
        }

        foreach (var chunk in await _documentStore.GetChunksAsync(existing.Id, cancellationToken))
        {
            if (!chunk.Embedding.IsEmpty && !embeddings.ContainsKey(chunk.Text))
            {
                embeddings[chunk.Text] = chunk.Embedding;
            }
        }

        return embeddings;
    }

    private async Task<ReadOnlyMemory<float>> ResolveEmbeddingAsync(
        string text,
        Dictionary<string, ReadOnlyMemory<float>> reusable,
        CancellationToken cancellationToken)
    {
        if (reusable.TryGetValue(text, out var cached) && !cached.IsEmpty)
        {
            return cached;
        }

        var generated = await _embeddingProvider.EmbedAsync(text, cancellationToken);

        if (generated.IsEmpty)
        {
            throw new Domain.Exceptions.DomainRuleException("Provedor de embeddings retornou vetor vazio.");
        }

        reusable[text] = generated;
        return generated;
    }

    private async Task<int> MarkMissingDocumentsAsync(
        ProjectScope scope,
        HashSet<Guid> processedSourceIds,
        HashSet<string> discovered,
        CancellationToken cancellationToken)
    {
        var documents = await _documentStore.ListAsync(scope, cancellationToken: cancellationToken);
        var missing = 0;

        foreach (var document in documents)
        {
            if (!processedSourceIds.Contains(document.SourceId)
                || discovered.Contains(BuildKey(document.SourceId, document.Path)))
            {
                continue;
            }

            await _documentStore.UpdateAsync(document.MarkMissing(_clock.UtcNow), cancellationToken);
            missing++;
        }

        return missing;
    }

    private static async Task<string> ComputeHashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81_920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static string BuildKey(Guid sourceId, string relativePath) => $"{sourceId:N}|{relativePath}";

    private enum FileOutcome
    {
        Created,
        Updated,
        Unchanged,
        Failed,
    }

    private readonly record struct FileProcessingResult(FileOutcome Outcome, string? Reason);
}
