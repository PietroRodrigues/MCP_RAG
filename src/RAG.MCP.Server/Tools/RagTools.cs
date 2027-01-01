using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using RAG.Domain.Contracts;
using RAG.Domain.Enums;
using RAG.Domain.ValueObjects;
using RAG.MCP.Server.Options;
using RAG.MCP.Server.Results;

namespace RAG.MCP.Server.Tools;

/// <summary>
/// Ferramentas MCP de recuperação sobre documentos indexados.
/// Identidade/permissões vêm exclusivamente do principal autenticado.
/// </summary>
[McpServerToolType]
public sealed class RagTools
{
    private readonly IRetrievalStore _retrievalStore;
    private readonly IDocumentStore _documentStore;
    private readonly IScopeAuthorizer _authorizer;
    private readonly McpToolOptions _options;

    public RagTools(IRetrievalStore retrievalStore, IDocumentStore documentStore, IScopeAuthorizer authorizer, McpToolOptions options)
    {
        _retrievalStore = retrievalStore ?? throw new ArgumentNullException(nameof(retrievalStore));
        _documentStore = documentStore ?? throw new ArgumentNullException(nameof(documentStore));
        _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    [McpServerTool(Name = "rag_search")]
    public async Task<RagSearchResult> RagSearchAsync(
        [Description("Texto consultado.")] string query,
        [Description("Escopo (projeto) da consulta.")] string projectScope,
        [Description("Limite de resultados.")] int? maxResults = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(scope, "document:read", cancellationToken);

        var text = McpToolGuard.ValidateQuery(query);
        var results = await _retrievalStore.SearchChunksAsync(new RetrievalQuery
        {
            Text = text,
            Scope = scope,
            MaxResults = _options.ResolveMaxResults(maxResults),
        }, cancellationToken);

        var items = results.Select(result => new ChunkSearchItem(
            result.ChunkId,
            result.DocumentId,
            result.SourcePath,
            result.Text,
            result.Score,
            result.UpdatedAt)).ToList();

        return new RagSearchResult(scope.Name, items, items.Count);
    }

    [McpServerTool(Name = "rag_get_source")]
    public async Task<RagSourceResult> RagGetSourceAsync(
        [Description("Identificador do documento.")] Guid documentId,
        [Description("Escopo (projeto) do documento.")] string projectScope,
        [Description("Máximo de fragmentos devolvidos.")] int? maxChunks = null,
        CancellationToken cancellationToken = default)
    {
        var scope = McpToolGuard.ResolveScope(projectScope);
        await EnsureAllowedAsync(scope, "document:read", cancellationToken);

        var document = await _documentStore.FindAsync(documentId, scope, cancellationToken);
        if (document is null || document.Status != DocumentStatus.Indexed)
            throw new McpProtocolException("Documento não encontrado no escopo informado.", McpErrorCode.ResourceNotFound);

        var limit = Math.Clamp(maxChunks is > 0 ? maxChunks.Value : _options.MaxChunksPerSource, 1, _options.MaxChunksPerSource);
        var chunks = await _documentStore.GetChunksAsync(documentId, cancellationToken);
        var items = chunks.Take(limit)
            .Select(chunk => new ChunkSearchItem(chunk.Id, chunk.DocumentId, document.Path, chunk.Text, Score: 0d, chunk.UpdatedAt))
            .ToList();

        return new RagSourceResult(document.Id, document.Path, document.Kind, document.Status, document.ChunkCount, items);
    }

    private async Task EnsureAllowedAsync(ProjectScope scope, string requiredPermission, CancellationToken cancellationToken)
    {
        var identity = McpRequestIdentity.GetIdentity();

        if (McpRequestIdentity.IsAuthenticated && !McpRequestIdentity.HasPermission(requiredPermission))
            throw new McpProtocolException("Permissão insuficiente para esta operação.", McpErrorCode.InvalidRequest);

        if (await _authorizer.IsAllowedAsync(identity, scope, cancellationToken))
            return;

        throw new McpProtocolException("Acesso negado ao escopo informado.", McpErrorCode.InvalidRequest);
    }
}
