using Microsoft.Extensions.DependencyInjection;
using RAG.Application.UseCases;
using RAG.Domain.Contracts;
using RAG.Host.Configuration;
using RAG.Host.Security.DependencyInjection;
using RAG.Infrastructure.Embeddings;
using RAG.Infrastructure.Identifiers;
using RAG.Infrastructure.Persistence;
using RAG.Infrastructure.Time;
using RAG.Ingestion;
using RAG.MCP.Server.Options;
using RAG.MCP.Server.Tools;
using RAG.Memory;

namespace RAG.Host.Composition;

/// <summary>
/// Composition root compartilhado pelos transportes MCP. Mantém um único registro de serviços
/// para o modo Streamable HTTP e para o modo STDIO, evitando duplicação de configuração.
/// </summary>
public static class RagServiceCollectionExtensions
{
    /// <summary>Registra infraestrutura, memória, ingestão, casos de uso e ferramentas MCP.</summary>
    public static IServiceCollection AddRagServices(this IServiceCollection services, RagOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton(new SqliteDatabase(options.DatabasePath));
        services.AddSingleton<SchemaInitializer>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IIdGenerator, GuidIdGenerator>();
        services.AddSingleton<IEmbeddingProvider, HashingEmbeddingProvider>();

        services.AddSingleton<ISourceStore>(serviceProvider =>
            new SqliteSourceStore(serviceProvider.GetRequiredService<SqliteDatabase>()));

        services.AddSingleton<IDocumentStore>(serviceProvider =>
            new SqliteDocumentStore(serviceProvider.GetRequiredService<SqliteDatabase>()));

        services.AddSingleton<IMemoryStore>(serviceProvider =>
            new SqliteMemoryStore(
                serviceProvider.GetRequiredService<SqliteDatabase>(),
                serviceProvider.GetRequiredService<IClock>(),
                serviceProvider.GetRequiredService<IEmbeddingProvider>()));

        services.AddSingleton<IRetrievalStore>(serviceProvider =>
            new SqliteRetrievalStore(
                serviceProvider.GetRequiredService<SqliteDatabase>(),
                serviceProvider.GetRequiredService<IEmbeddingProvider>(),
                serviceProvider.GetRequiredService<IClock>(),
                options.Retrieval.MaxResultsCeiling));

        services.AddSingleton(serviceProvider =>
            new MemoryPipeline(
                serviceProvider.GetRequiredService<IMemoryStore>(),
                serviceProvider.GetRequiredService<IRetrievalStore>(),
                serviceProvider.GetRequiredService<IIdGenerator>(),
                serviceProvider.GetRequiredService<IClock>()));

        services.AddSingleton<IIngestionStateStore>(serviceProvider =>
            new SqliteIngestionStateStore(serviceProvider.GetRequiredService<SqliteDatabase>()));

        services.AddSingleton<IIngestionLockStore>(serviceProvider =>
            new SqliteIngestionLockStore(
                serviceProvider.GetRequiredService<SqliteDatabase>(),
                serviceProvider.GetRequiredService<IClock>()));

        services.AddSingleton(serviceProvider =>
            new IngestionPipeline(
                serviceProvider.GetRequiredService<ISourceStore>(),
                serviceProvider.GetRequiredService<IDocumentStore>(),
                serviceProvider.GetRequiredService<IIdGenerator>(),
                serviceProvider.GetRequiredService<IClock>(),
                serviceProvider.GetRequiredService<IEmbeddingProvider>()));

        services.AddSingleton(new IngestionCoordinatorOptions
        {
            LeaseDuration = TimeSpan.FromSeconds(Math.Max(1, options.Ingestion.LeaseSeconds)),
        });

        services.AddSingleton(serviceProvider =>
            new IngestionCoordinator(
                serviceProvider.GetRequiredService<ISourceStore>(),
                serviceProvider.GetRequiredService<IIngestionLockStore>(),
                serviceProvider.GetRequiredService<IIngestionStateStore>(),
                serviceProvider.GetRequiredService<IngestionPipeline>(),
                serviceProvider.GetRequiredService<IIdGenerator>(),
                serviceProvider.GetRequiredService<IClock>(),
                serviceProvider.GetRequiredService<IngestionCoordinatorOptions>()));

        services.AddSingleton(options.Ingestion);
        services.AddSingleton(options.Authorization);
        services.AddSingleton<IScopeAuthorizer, Security.ConfiguredScopeAuthorizer>();

        services.AddSingleton<IAuditStore>(serviceProvider =>
            new SqliteAuditStore(serviceProvider.GetRequiredService<SqliteDatabase>()));

        services.AddHostedService<Workers.IngestionWorker>();

        services.AddSingleton(serviceProvider =>
            new SaveMemoryUseCase(serviceProvider.GetRequiredService<MemoryPipeline>()));

        services.AddSingleton(serviceProvider =>
            new UpdateMemoryUseCase(
                serviceProvider.GetRequiredService<IMemoryStore>(),
                serviceProvider.GetRequiredService<IClock>()));

        services.AddSingleton(serviceProvider =>
            new ForgetMemoryUseCase(serviceProvider.GetRequiredService<IMemoryStore>()));

        // Administração local de fontes (doc, seção 12): consumida pelo CLI local (Fase 4).
        // Nenhuma tool MCP expõe estes casos de uso — Harnesses não cadastram diretórios.
        services.AddSingleton(serviceProvider =>
            new AddSourceUseCase(
                serviceProvider.GetRequiredService<ISourceStore>(),
                serviceProvider.GetRequiredService<IClock>()));

        services.AddSingleton(serviceProvider =>
            new RevokeSourceUseCase(serviceProvider.GetRequiredService<ISourceStore>()));

        services.AddSingleton(serviceProvider =>
            new ListSourcesUseCase(serviceProvider.GetRequiredService<ISourceStore>()));

        services.AddSingleton(serviceProvider =>
            new RemoveSourceUseCase(serviceProvider.GetRequiredService<ISourceStore>()));

        services.AddSingleton(new McpToolOptions
        {
            MaxResults = options.Retrieval.MaxResults,
            MaxResultsCeiling = options.Retrieval.MaxResultsCeiling,
        });

        services.AddSingleton<MemoryTools>();
        services.AddSingleton<RagTools>();

        // Segurança: autenticação, autorização, validação HTTP, tokens
        services.AddRagSecurity(configuration);

        return services;
    }
}
