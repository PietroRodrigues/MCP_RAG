using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RAG.Host.Configuration;
using RAG.Host.Observability;
using RAG.Host.Security.Configuration;

namespace RAG.Integration.Tests;

public class ObservabilityTests
{
    [Fact]
    public void Desativada_nao_registra_servicos_de_observabilidade()
    {
        var services = new ServiceCollection();

        var returned = services.AddRagObservability(new RagObservabilityOptions { Enabled = false });

        Assert.Same(services, returned);
        Assert.Empty(services);
    }

    [Fact]
    public void Ativada_registra_instrumentação_e_constrói_o_contêiner()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddRagObservability(new RagObservabilityOptions { Enabled = true, ServiceName = "rag-memory-tests" });

        Assert.NotEmpty(services);

        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.NotNull(provider);
        Assert.NotNull(RagDiagnostics.ActivitySource);
    }

    [Fact]
    public void RecordCycle_não_lança_quando_nenhum_exporter_está_ativo()
    {
        RagDiagnostics.RecordCycle(new IngestionCycleSummary(1, 2, 3, 0, 0));
    }
}

/// <summary>Host com observabilidade ativada, para verificação de ponta a ponta.</summary>
public class ObservabilityHostFactory : WebApplicationFactory<Program>
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "rag-observabilidade-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Rag:DatabasePath"] = Path.Combine(_directory, "rag.db"),
                ["Rag:Transport"] = "http",
                ["Rag:Observability:Enabled"] = "true",
                ["Rag:Observability:OtlpEndpoint"] = "http://localhost:4317",
            }))
            .ConfigureServices(services =>
            {
                // Desabilita todas as validações de segurança para testes
                services.Configure<RagAuthenticationOptions>(options =>
                {
                    options.Enabled = false;
                    options.OriginValidation.Enabled = false;
                    options.HostValidation.Enabled = false;
                    options.DnsRebinding.Enabled = false;
                });
            });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

public class ObservabilityEndpointTests : IClassFixture<ObservabilityHostFactory>
{
    private readonly ObservabilityHostFactory _factory;

    public ObservabilityEndpointTests(ObservabilityHostFactory factory) => _factory = factory;

    [Fact]
    public async Task Host_com_observabilidade_ativada_continua_atendendo()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        response.EnsureSuccessStatusCode();

        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal("ok", document.RootElement.GetProperty("status").GetString());
    }
}
