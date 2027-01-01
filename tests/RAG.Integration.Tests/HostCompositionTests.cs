using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using RAG.Application.UseCases;
using RAG.Domain.Contracts;
using RAG.Host.Composition;
using RAG.Host.Configuration;
using RAG.Host.Workers;
using RAG.Ingestion;
using RAG.MCP.Server;
using RAG.MCP.Server.Options;
using RAG.MCP.Server.Tools;
using RAG.Memory;

namespace RAG.Integration.Tests;

/// <summary>
/// Valida o composition root usado pelos transportes MCP: o grafo de dependências deve estar
/// completo e resolvível sem exceção (Etapa 8).
/// </summary>
public class HostCompositionTests
{
    private static IConfiguration CreateTestConfiguration()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Rag:Authentication:Enabled"] = "false",
                ["Rag:Authentication:Scheme"] = "Bearer",
                ["Rag:Authentication:TokenExpirationHours"] = "8760",
                ["Rag:Authentication:OriginValidation:Enabled"] = "true",
                ["Rag:Authentication:HostValidation:Enabled"] = "true",
                ["Rag:Authentication:DnsRebinding:Enabled"] = "true",
            }!)
            .Build();
    }

    [Fact]
    public void AddRagServices_resolve_todo_o_grafo_de_dependencias()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rag-composicao-" + Guid.NewGuid().ToString("N"));
        var configuration = CreateTestConfiguration();

        try
        {
            var options = new RagOptions { DatabasePath = Path.Combine(directory, "rag.db") };

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddRagServices(options, configuration);
            services.AddMcpServer().AddRagMcpTools();

            using var provider = services.BuildServiceProvider(validateScopes: true);

            Assert.NotNull(provider.GetRequiredService<ISourceStore>());
            Assert.NotNull(provider.GetRequiredService<IDocumentStore>());
            Assert.NotNull(provider.GetRequiredService<IMemoryStore>());
            Assert.NotNull(provider.GetRequiredService<IRetrievalStore>());
            Assert.NotNull(provider.GetRequiredService<MemoryPipeline>());
            Assert.NotNull(provider.GetRequiredService<IngestionPipeline>());
            Assert.NotNull(provider.GetRequiredService<SaveMemoryUseCase>());
            Assert.NotNull(provider.GetRequiredService<UpdateMemoryUseCase>());
            Assert.NotNull(provider.GetRequiredService<ForgetMemoryUseCase>());
            Assert.NotNull(provider.GetRequiredService<MemoryTools>());
            Assert.NotNull(provider.GetRequiredService<RagTools>());
            Assert.NotNull(provider.GetRequiredService<IIngestionStateStore>());
            Assert.NotNull(provider.GetRequiredService<IIngestionLockStore>());
            Assert.NotNull(provider.GetRequiredService<IngestionCoordinator>());
            Assert.Contains(
                provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>(),
                hosted => hosted is IngestionWorker);
            Assert.Equal(options.Retrieval.MaxResultsCeiling, provider.GetRequiredService<McpToolOptions>().MaxResultsCeiling);
            Assert.Equal(TimeSpan.FromSeconds(options.Ingestion.LeaseSeconds), provider.GetRequiredService<IngestionCoordinatorOptions>().LeaseDuration);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void AddRagServices_registra_opções_de_recuperação_vindas_da_configuração()
    {
        var directory = Path.Combine(Path.GetTempPath(), "rag-composicao-" + Guid.NewGuid().ToString("N"));
        var configuration = CreateTestConfiguration();

        try
        {
            var options = new RagOptions { DatabasePath = Path.Combine(directory, "rag.db") };
            options.Retrieval.MaxResults = 7;
            options.Retrieval.MaxResultsCeiling = 21;

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddRagServices(options, configuration);

            using var provider = services.BuildServiceProvider(validateScopes: true);

            var toolOptions = provider.GetRequiredService<McpToolOptions>();

            Assert.Equal(7, toolOptions.MaxResults);
            Assert.Equal(21, toolOptions.MaxResultsCeiling);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
