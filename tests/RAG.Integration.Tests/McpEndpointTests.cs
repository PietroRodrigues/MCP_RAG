using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RAG.Host.Security.Configuration;

namespace RAG.Integration.Tests;

/// <summary>
/// Validação de ponta a ponta do transporte Streamable HTTP: inicializa a sessão MCP e
/// confirma que as oito ferramentas do contrato são descobertas pelo protocolo.
/// </summary>
public class McpEndpointTests : IClassFixture<McpEndpointTests.HostFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HostFactory _factory;

    public McpEndpointTests(HostFactory factory) => _factory = factory;

    [Fact]
    public async Task Endpoint_mcp_divulga_as_oito_ferramentas_do_contrato()
    {
        var client = CreateMcpClient();

        await InitializeAsync(client);

        var response = await client.PostAsync(
            "/mcp",
            CreateJsonContent("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}"""));

        response.EnsureSuccessStatusCode();

        var payload = ReadServerMessage(await response.Content.ReadAsStringAsync());
        var tools = payload.RootElement
            .GetProperty("result")
            .GetProperty("tools")
            .EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString())
            .ToList();

        Assert.Equal(
            new[]
            {
                "memory_save",
                "memory_update",
                "memory_forget",
                "memory_search",
                "memory_retrieve",
                "memory_context",
                "rag_search",
                "rag_get_source",
            },
            tools);
    }

    [Fact]
    public async Task Health_responde_com_informações_do_host()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal("ok", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("http", document.RootElement.GetProperty("transport").GetString());
        Assert.Equal("/mcp", document.RootElement.GetProperty("mcpEndpoint").GetString());
    }

    private static async Task InitializeAsync(HttpClient client)
    {
        var response = await client.PostAsync(
            "/mcp",
            CreateJsonContent(
                """
                {"jsonrpc":"2.0","id":1,"method":"initialize","params":{
                  "protocolVersion":"2025-06-18",
                  "capabilities":{},
                  "clientInfo":{"name":"rag-integration-tests","version":"1.0.0"}
                }}
                """));

        response.EnsureSuccessStatusCode();
    }

    private HttpClient CreateMcpClient()
    {
        var client = _factory.CreateClient();

        // O transporte Streamable HTTP exige Accept combinando JSON e SSE.
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");

        return client;
    }

    private static StringContent CreateJsonContent(string json) =>
        new(json, System.Text.Encoding.UTF8, "application/json");

    private static JsonDocument ReadServerMessage(string content)
    {
        // O transporte Streamable HTTP responde em SSE: a mensagem útil vem na linha "data:".
        var dataLine = content
            .Split('\n')
            .Select(line => line.Trim())
            .LastOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal));

        Assert.NotNull(dataLine);

        return JsonDocument.Parse(dataLine["data:".Length..].Trim());
    }

    public sealed class HostFactory : WebApplicationFactory<Program>
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "rag-mcp-endpoint-" + Guid.NewGuid().ToString("N"));

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
            builder
                .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Rag:DatabasePath"] = Path.Combine(_directory, "rag.db"),
                    ["Rag:Transport"] = "http",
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
}
