using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RAG.Application.UseCases;
using RAG.Domain.Contracts;
using RAG.Domain.Entities;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.MCP.Server.Options;
using RAG.MCP.Server.Results;
using RAG.Memory;

// O namespace RAG.Memory colide com o tipo Memory; o alias mantém a referência explícita.
using MemoryEntity = RAG.Domain.Entities.Memory;

namespace RAG.MCP.Server.Tools;

/// <summary>
/// Ferramentas MCP de memória (seção 4 do ArquiteturaBase). Responsabilidade exclusiva de adaptação:
/// valida entrada, aplica limites, autoriza o escopo da identidade, mapeia erros e delega aos
/// casos de uso e stores. Nenhuma regra de negócio vive aqui.
/// </summary>
[McpServerToolType]
public sealed class MemoryTools
{
    private const string Actor = "mcp";

    private readonly SaveMemoryUseCase _saveMemory;
    private readonly UpdateMemoryUseCase _updateMemory;
    private readonly ForgetMemoryUseCase _forgetMemory;
    private readonly IMemoryStore _memoryStore;
    private readonly IRetrievalStore _retrievalStore;
    private readonly IDocumentStore _documentStore;
    private readonly IScopeAuthorizer _authorizer;
    private readonly McpToolOptions _options;

    public MemoryTools(
        SaveMemoryUseCase saveMemory,
        UpdateMemoryUseCase updateMemory,
        ForgetMemoryUseCase forgetMemory,
        IMemoryStore memoryStore,
        IRetrievalStore retrievalStore,
        IDocumentStore documentStore,
        IScopeAuthorizer authorizer,
        McpToolOptions options)
    {
        _saveMemory = saveMemory ?? throw new ArgumentNullException(nameof(saveMemory));
        _updateMemory = updateMemory ?? throw new ArgumentNullException(nameof(updateMemory));
        _forgetMemory = forgetMemory ?? throw new ArgumentNullException(nameof(forgetMemory));
        _memoryStore = memoryStore ?? throw new ArgumentNullException(nameof(memoryStore));
        _retrievalStore = retrievalStore ?? throw new ArgumentNullException(nameof(retrievalStore));
        _documentStore = documentStore ?? throw new ArgumentNullException(nameof(documentStore));
        _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    [McpServerTool(Name = "memory_save")]
    public async Task<MemorySaveResult> MemorySaveAsync(
        [Description("Conteúdo do conhecimento a persistir.")] string content,
        [Description("Escopo (projeto) ao qual a memória pertence.")] string projectScope,
        [Description("Categoria opcional; quando omitida é inferida por heurística.")] MemoryCategory? category = null,
        [Description("Origem do conhecimento.")] Provenance provenance = Provenance.User,
        [Description("Importância entre 0 e 1.")] double importance = 0.5,
        [Description("Confiança entre 0 e 1; quando omitida é inferida.")] double? confidence = null,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        var validated = McpToolGuard.ValidateContent(content, _options.MaxContentLength);

        var outcome = await _saveMemory.ExecuteAsync(
            new SaveMemoryCommand(validated, category, provenance, importance, confidence, Actor),
            scope,
            cancellationToken);

        var memory = outcome.MemoryId is null
            ? null
            : await _memoryStore.FindAsync(outcome.MemoryId.Value, scope, cancellationToken);

        var persisted = outcome.Result is MemoryProcessingResult.Persisted
            or MemoryProcessingResult.PendingReview
            or MemoryProcessingResult.Updated;

        return new MemorySaveResult(persisted, outcome.MemoryId, outcome.Category, memory?.Status, outcome.Reason);
    }

    [McpServerTool(Name = "memory_update")]
    public async Task<MemoryMutationResult> MemoryUpdateAsync(
        [Description("Identificador da memória.")] Guid memoryId,
        [Description("Escopo (projeto) da memória.")] string projectScope,
        [Description("Novo conteúdo.")] string content,
        [Description("Confiança associada ao novo conteúdo.")] double confidence,
        [Description("Motivo da atualização.")] string? reason = null,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        var validated = McpToolGuard.ValidateContent(content, _options.MaxContentLength);
        McpToolGuard.ValidateReason(reason);

        var updated = await _updateMemory.ExecuteAsync(memoryId, validated, confidence, scope, Actor, reason, cancellationToken);

        if (updated is null)
        {
            throw new McpProtocolException("Memória não encontrada no escopo informado.", McpErrorCode.ResourceNotFound);
        }

        return new MemoryMutationResult(true, updated.Id, updated.Version, null);
    }

    [McpServerTool(Name = "memory_forget")]
    public async Task<MemoryMutationResult> MemoryForgetAsync(
        [Description("Identificador da memória.")] Guid memoryId,
        [Description("Escopo (projeto) da memória.")] string projectScope,
        [Description("Motivo da exclusão.")] string? reason = null,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        McpToolGuard.ValidateReason(reason);

        var removed = await _forgetMemory.ExecuteAsync(memoryId, scope, Actor, reason, cancellationToken);

        if (!removed)
        {
            throw new McpProtocolException("Memória não encontrada no escopo informado.", McpErrorCode.ResourceNotFound);
        }

        return new MemoryMutationResult(true, memoryId, null, null);
    }

    [McpServerTool(Name = "memory_search")]
    public async Task<MemorySearchResult> MemorySearchAsync(
        [Description("Texto consultado.")] string query,
        [Description("Escopo (projeto) da consulta.")] string projectScope,
        [Description("Categoria opcional.")] MemoryCategory? category = null,
        [Description("Estado opcional; sem valor, memórias descartadas são excluídas.")] MemoryStatus? status = null,
        [Description("Confiança mínima aceita.")] double minConfidence = 0d,
        [Description("Limite de resultados.")] int? maxResults = null,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        var text = McpToolGuard.ValidateQuery(query);

        var results = await _retrievalStore.SearchMemoriesAsync(new RetrievalQuery
        {
            Text = text,
            Scope = scope,
            Category = category,
            Status = status,
            MinConfidence = minConfidence,
            MaxResults = _options.ResolveMaxResults(maxResults),
        }, cancellationToken);

        var items = results.Select(ToSearchItem).ToList();

        return new MemorySearchResult(scope.Name, items, items.Count);
    }

    [McpServerTool(Name = "memory_retrieve")]
    public async Task<MemoryRetrieveResult> MemoryRetrieveAsync(
        [Description("Identificador da memória.")] Guid memoryId,
        [Description("Escopo (projeto) da memória.")] string projectScope,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        var memory = await _memoryStore.FindAsync(memoryId, scope, cancellationToken);

        if (memory is null)
        {
            throw new McpProtocolException("Memória não encontrada no escopo informado.", McpErrorCode.ResourceNotFound);
        }

        return new MemoryRetrieveResult(ToSearchItem(memory));
    }

    [McpServerTool(Name = "memory_context")]
    public async Task<MemoryContextResult> MemoryContextAsync(
        [Description("Escopo (projeto) do contexto.")] string projectScope,
        [Description("Máximo de memórias retornadas.")] int? maxItems = null,
        [Description("Incluir metadados dos documentos do escopo.")] bool includeDocuments = true,
        [Description("Identidade do Harness solicitante; obrigatória quando a autorização estiver ativada.")] string? identity = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(identity, scope, cancellationToken);

        var limit = _options.ResolveMaxResults(maxItems);

        var memories = await _memoryStore.QueryAsync(new MemoryQuery
        {
            Scope = scope,
            Status = MemoryStatus.Active,
            MaxResults = limit,
        }, cancellationToken);

        var items = memories.Select(ToSearchItem).ToList();

        var documents = includeDocuments
            ? (await _documentStore.ListAsync(scope, cancellationToken: cancellationToken)).Select(ToDocumentItem).ToList()
            : [];

        return new MemoryContextResult(scope.Name, items, documents, items.Count + documents.Count);
    }

    private async Task EnsureAllowedAsync(string? identity, ProjectScope scope, CancellationToken cancellationToken)
    {
        if (await _authorizer.IsAllowedAsync(identity, scope, cancellationToken))
        {
            return;
        }

        // Mensagem genérica: não revela se o escopo existe nem quais identidades são válidas.
        throw new McpProtocolException("Acesso negado ao escopo informado.", McpErrorCode.InvalidRequest);
    }

    private static MemorySearchItem ToSearchItem(MemoryEntity memory) => new(
        memory.Id,
        memory.Category,
        memory.Content,
        memory.Scope.Name,
        memory.Status,
        memory.Confidence,
        memory.Provenance,
        memory.UpdatedAt,
        Score: 0d);

    private static MemorySearchItem ToSearchItem(RetrievedMemory memory) => new(
        memory.MemoryId,
        memory.Category,
        memory.Content,
        memory.Scope.Name,
        memory.Status,
        memory.Confidence,
        memory.Provenance,
        memory.UpdatedAt,
        memory.Score);

    private static DocumentContextItem ToDocumentItem(Document document) => new(
        document.Id,
        document.Path,
        document.Kind,
        document.Status,
        document.ChunkCount,
        document.UpdatedAt);
}
