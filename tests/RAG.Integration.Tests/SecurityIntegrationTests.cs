using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RAG.Host.Security.Configuration;
using RAG.Infrastructure.Security.Tokens;
using RAG.Infrastructure.Security.Tokens.Models;

namespace RAG.Integration.Tests;

public class SecurityIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Requisicao_anonima_ao_mcp_retorna_401_quando_auth_habilitada()
    {
        await using var factory = new SecureHostFactory();
        using var client = CreateMcpClient(factory);

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ToolsList_exige_autenticacao_quando_auth_habilitada()
    {
        await using var factory = new SecureHostFactory();
        using var client = CreateMcpClient(factory);

        var response = await client.PostAsync("/mcp", CreateJsonContent("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}"""));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_valido_permite_inicializar_e_listar_tools()
    {
        await using var factory = new SecureHostFactory();
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read", "memory:write", "memory:delete", "document:read"]);
        using var client = CreateMcpClient(factory, token);

        var init = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        init.EnsureSuccessStatusCode();

        var list = await client.PostAsync("/mcp", CreateJsonContent("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}"""));
        list.EnsureSuccessStatusCode();
        using var payload = ReadServerMessage(await list.Content.ReadAsStringAsync());
        var tools = payload.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray();
        Assert.Contains("memory_save", tools);
        Assert.Equal(8, tools.Length);
    }

    [Fact]
    public async Task Token_invalido_retorna_401()
    {
        await using var factory = new SecureHostFactory();
        using var client = CreateMcpClient(factory, "ALMA.invalid.token.signature");

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_revogado_retorna_401()
    {
        await using var factory = new SecureHostFactory();
        var (token, credentialId) = await SeedCredentialWithIdAsync(factory, "harness-revogado", ["projeto-a"], ["memory:read"]);
        using (var scope = factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ITokenStore>();
            await store.RevokeAsync(credentialId, "teste");
        }

        using var client = CreateMcpClient(factory, token);
        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_expirado_retorna_401()
    {
        await using var factory = new SecureHostFactory();
        // cria credencial já expirada
        using (var scope = factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ITokenStore>();
            var generator = scope.ServiceProvider.GetRequiredService<TokenGenerator>();
            var id = Guid.NewGuid();
            var generated = generator.GenerateToken(id);
            var expired = new HarnessCredential
            {
                Id = id,
                Identity = "harness-expirado",
                TokenHash = generated.TokenHash,
                Salt = generated.Salt,
                Scopes = ["projeto-a"],
                Permissions = ["memory:read"],
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-2),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            };
            await store.CreateAsync(expired);
        }

        // token estruturalmente válido mas credencial expirada no store
        var token = await CreateTokenForExistingCredentialAsync(factory, "harness-expirado");
        using var client = CreateMcpClient(factory, token);
        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Permissao_insuficiente_retorna_erro_na_tool()
    {
        await using var factory = new SecureHostFactory();
        var token = await SeedCredentialAsync(factory, "harness-leitura", ["projeto-a"], ["memory:read"]);
        using var client = CreateMcpClient(factory, token);
        await InitializeAsync(client);

        var call = await client.PostAsync("/mcp", CreateJsonContent(ToolCallPayload(3, "memory_save", new { content = "x", projectScope = "projeto-a" })));
        call.EnsureSuccessStatusCode();
        using var payload = ReadServerMessage(await call.Content.ReadAsStringAsync());
        AssertError(payload, "permiss");
    }

    [Fact]
    public async Task Escopo_nao_autorizado_retorna_erro_na_tool()
    {
        await using var factory = new SecureHostFactory();
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:write"]);
        using var client = CreateMcpClient(factory, token);
        await InitializeAsync(client);

        var call = await client.PostAsync("/mcp", CreateJsonContent(ToolCallPayload(4, "memory_save", new { content = "segredo", projectScope = "projeto-b" })));
        call.EnsureSuccessStatusCode();
        using var payload = ReadServerMessage(await call.Content.ReadAsStringAsync());
        AssertError(payload, "acesso negado");
    }

    [Fact]
    public async Task Origin_invalido_retorna_403()
    {
        await using var factory = new SecureHostFactory(configure: cfg =>
        {
            cfg["Rag:Authentication:OriginValidation:Enabled"] = "true";
            cfg["Rag:Authentication:OriginValidation:AllowedOrigins:0"] = "http://localhost:*";
        });
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read"]);
        using var client = CreateMcpClient(factory, token);
        client.DefaultRequestHeaders.Add("Origin", "http://evil.example");

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Host_invalido_retorna_403()
    {
        await using var factory = new SecureHostFactory(configure: cfg =>
        {
            cfg["Rag:Authentication:HostValidation:Enabled"] = "true";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:0"] = "localhost";
        });
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read"]);
        using var client = CreateMcpClient(factory, token);
        client.DefaultRequestHeaders.Host = "evil.example";

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Loopback_localhost_autorizado()
    {
        await using var factory = new SecureHostFactory(configure: cfg =>
        {
            cfg["Rag:Authentication:HostValidation:Enabled"] = "true";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:0"] = "localhost";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:1"] = "127.0.0.1";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:2"] = "::1";
            cfg["Rag:Authentication:DnsRebinding:Enabled"] = "true";
        });
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read", "memory:write"]);
        using var client = CreateMcpClient(factory, token);
        client.DefaultRequestHeaders.Host = "localhost";

        var init = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        init.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Dois_harnesses_simultaneos_isolados_por_escopo()
    {
        await using var factory = new SecureHostFactory();
        var tokenA = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read", "memory:write"]);
        var tokenB = await SeedCredentialAsync(factory, "harness-b", ["projeto-b"], ["memory:read", "memory:write"]);

        using var clientA = CreateMcpClient(factory, tokenA);
        using var clientB = CreateMcpClient(factory, tokenB);
        await InitializeAsync(clientA);
        await InitializeAsync(clientB);

        var saveA = await clientA.PostAsync("/mcp", CreateJsonContent(ToolCallPayload(10, "memory_save", new { content = "memoria A", projectScope = "projeto-a" })));
        saveA.EnsureSuccessStatusCode();

        var saveB = await clientB.PostAsync("/mcp", CreateJsonContent(ToolCallPayload(11, "memory_save", new { content = "memoria B", projectScope = "projeto-b" })));
        saveB.EnsureSuccessStatusCode();

        // A não acessa B
        var cross = await clientA.PostAsync("/mcp", CreateJsonContent(ToolCallPayload(12, "memory_search", new { query = "memoria", projectScope = "projeto-b" })));
        cross.EnsureSuccessStatusCode();
        using var crossPayload = ReadServerMessage(await cross.Content.ReadAsStringAsync());
        AssertError(crossPayload, "acesso negado");
    }

    [Fact]
    public async Task Revogacao_de_um_harness_nao_interrompe_outro()
    {
        await using var factory = new SecureHostFactory();
        var (tokenA, credA) = await SeedCredentialWithIdAsync(factory, "harness-a", ["projeto-a"], ["memory:read", "memory:write"]);
        var tokenB = await SeedCredentialAsync(factory, "harness-b", ["projeto-b"], ["memory:read", "memory:write"]);

        using (var scope = factory.Services.CreateScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ITokenStore>();
            await store.RevokeAsync(credA, "revogado no teste");
        }

        using var clientA = CreateMcpClient(factory, tokenA);
        using var clientB = CreateMcpClient(factory, tokenB);

        var a = await clientA.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode);

        var b = await clientB.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        b.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task IPv4_loopback_literal_permitido_quando_host_permitido()
    {
        await using var factory = new SecureHostFactory(configure: cfg =>
        {
            cfg["Rag:Authentication:HostValidation:Enabled"] = "true";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:0"] = "127.0.0.1";
            cfg["Rag:Authentication:DnsRebinding:Enabled"] = "true";
        });
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read"]);
        using var client = CreateMcpClient(factory, token);
        client.DefaultRequestHeaders.Host = "127.0.0.1";

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task IPv6_loopback_literal_permitido_quando_host_permitido()
    {
        await using var factory = new SecureHostFactory(configure: cfg =>
        {
            cfg["Rag:Authentication:HostValidation:Enabled"] = "true";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:0"] = "::1";
            cfg["Rag:Authentication:HostValidation:AllowedHosts:1"] = "[::1]";
            cfg["Rag:Authentication:DnsRebinding:Enabled"] = "true";
        });
        var token = await SeedCredentialAsync(factory, "harness-a", ["projeto-a"], ["memory:read"]);
        using var client = CreateMcpClient(factory, token);
        client.DefaultRequestHeaders.Host = "[::1]";

        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        response.EnsureSuccessStatusCode();
    }

    private static async Task<string> SeedCredentialAsync(WebApplicationFactory<Program> factory, string identity, string[] scopes, string[] permissions)
        => (await SeedCredentialWithIdAsync(factory, identity, scopes, permissions)).Token;

    private static async Task<(string Token, Guid Id)> SeedCredentialWithIdAsync(WebApplicationFactory<Program> factory, string identity, string[] scopes, string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ITokenStore>();
        var generator = scope.ServiceProvider.GetRequiredService<TokenGenerator>();
        var id = Guid.NewGuid();
        var generated = generator.GenerateToken(id);
        await store.CreateAsync(new HarnessCredential
        {
            Id = id,
            Identity = identity,
            TokenHash = generated.TokenHash,
            Salt = generated.Salt,
            Scopes = scopes.ToList(),
            Permissions = permissions.ToList(),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        return (generated.Token, id);
    }

    private static async Task<string> CreateTokenForExistingCredentialAsync(WebApplicationFactory<Program> factory, string identity)
    {
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ITokenStore>();
        var generator = scope.ServiceProvider.GetRequiredService<TokenGenerator>();
        var existing = await store.GetByIdentityAsync(identity);
        Assert.NotNull(existing);
        var generated = generator.GenerateToken(existing!.Id);
        // atualiza hash/salt para o novo token gerado (mantém mesma credencial/id)
        await store.UpdateAsync(new HarnessCredential
        {
            Id = existing.Id,
            Identity = existing.Identity,
            TokenHash = generated.TokenHash,
            Salt = generated.Salt,
            Scopes = existing.Scopes,
            Permissions = existing.Permissions,
            CreatedAt = existing.CreatedAt,
            ExpiresAt = existing.ExpiresAt,
            LastUsedAt = existing.LastUsedAt,
            IsRevoked = existing.IsRevoked,
            RevocationReason = existing.RevocationReason,
            Metadata = existing.Metadata
        });
        return generated.Token;
    }

    private static HttpClient CreateMcpClient(WebApplicationFactory<Program> factory, string? token = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        if (!string.IsNullOrWhiteSpace(token))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static StringContent CreateJsonContent(string json) => new(json, Encoding.UTF8, "application/json");

    private static string InitializePayload() =>
        """
        {"jsonrpc":"2.0","id":1,"method":"initialize","params":{
          "protocolVersion":"2025-06-18",
          "capabilities":{},
          "clientInfo":{"name":"security-tests","version":"1.0.0"}
        }}
        """;

    private static string ToolCallPayload(int id, string tool, object arguments) =>
        JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            method = "tools/call",
            @params = new { name = tool, arguments }
        }, JsonOptions);

    private static async Task InitializeAsync(HttpClient client)
    {
        var response = await client.PostAsync("/mcp", CreateJsonContent(InitializePayload()));
        response.EnsureSuccessStatusCode();
        _ = await response.Content.ReadAsStringAsync();
    }

    private static void AssertError(JsonDocument payload, string contains)
    {
        if (payload.RootElement.TryGetProperty("error", out var error))
        {
            var message = error.GetProperty("message").GetString() ?? string.Empty;
            Assert.Contains(contains, message, StringComparison.OrdinalIgnoreCase);
            return;
        }

        // tool error shape
        if (payload.RootElement.TryGetProperty("result", out var result))
        {
            var text = result.ToString();
            Assert.Contains(contains, text, StringComparison.OrdinalIgnoreCase);
            return;
        }

        Assert.Fail("Resposta não contém erro.");
    }

    private static JsonDocument ReadServerMessage(string content)
    {
        var dataLine = content.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal));
        Assert.NotNull(dataLine);
        return JsonDocument.Parse(dataLine["data:".Length..].Trim());
    }

    public sealed class SecureHostFactory : WebApplicationFactory<Program>
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "rag-sec-tests-" + Guid.NewGuid().ToString("N"));
        private readonly Action<Dictionary<string, string?>>? _configure;

        public SecureHostFactory(Action<Dictionary<string, string?>>? configure = null)
        {
            _configure = configure;
        }

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["Rag:DatabasePath"] = Path.Combine(_directory, "rag.db"),
                    ["Rag:Transport"] = "http",
                    ["Rag:Authentication:Enabled"] = "true",
                    ["Rag:Authentication:Scheme"] = "Bearer",
                    ["Rag:Authentication:SigningKeyBase64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef")),
                    ["Rag:Authentication:TokenExpirationHours"] = "24",
                    ["Rag:Authentication:OriginValidation:Enabled"] = "false",
                    ["Rag:Authentication:HostValidation:Enabled"] = "false",
                    ["Rag:Authentication:DnsRebinding:Enabled"] = "false",
                };
                _configure?.Invoke(values);
                configuration.AddInMemoryCollection(values);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (Directory.Exists(_directory))
            {
                try { Directory.Delete(_directory, recursive: true); } catch { }
            }
        }
    }
}
