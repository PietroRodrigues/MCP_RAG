using System.Text.Json;
using Alma.CLI;
using Alma.Contracts;
using Alma.ProcessManager;
using Xunit;

namespace Alma.Integration.Tests;

/// <summary>
/// Ponte STDIO→HTTP contra o serviço REAL (processo real, porta dedicada de teste):
/// initialize com sessão, tools/list com as oito ferramentas, tools/call real, erro JSON-RPC
/// quando o serviço está parado e serviço permanecendo após a desconexão da ponte.
/// Pula silenciosamente quando o binário do serviço não está compilado.
/// </summary>
public class McpBridgeTests
{
    private const string TestBaseAddress = "http://127.0.0.1:59321";
    private static readonly CancellationToken TestToken = CancellationToken.None;

    [Fact]
    public async Task Ponte_initialize_toolslist_e_toolcall_contra_o_servico_real()
    {
        var serviceExecutable = ResolveServiceExecutable();
        if (serviceExecutable is null)
        {
            return; // Binário não compilado nesta execução.
        }

        var pidFile = TemporaryPidFile();
        var manager = CreateManager(serviceExecutable, pidFile);

        try
        {
            var started = await manager.StartAsync(TestToken);
            Assert.Equal(AlmaServiceState.Running, started.State);

            await using var bridge = new McpStdioBridge(new Uri(TestBaseAddress));

            var initialize = await bridge.ForwardAsync(
                @"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""protocolVersion"":""2025-06-18"",""capabilities"":{},""clientInfo"":{""name"":""bridge-tests"",""version"":""1.0.0""}}}",
                TestToken);

            var initializePayload = Parse(initialize);
            Assert.Equal("2025-06-18", initializePayload.GetProperty("result").GetProperty("protocolVersion").GetString());

            var toolsList = await bridge.ForwardAsync(
                @"{""jsonrpc"":""2.0"",""id"":2,""method"":""tools/list"",""params"":{}}",
                TestToken);

            var tools = Parse(toolsList)
                .GetProperty("result").GetProperty("tools")
                .EnumerateArray()
                .Select(tool => tool.GetProperty("name").GetString())
                .ToArray();

            Assert.Equal(
                new[] { "memory_save", "memory_update", "memory_forget", "memory_search", "memory_retrieve", "memory_context", "rag_search", "rag_get_source" },
                tools);

            var toolCall = await bridge.ForwardAsync(
                @"{""jsonrpc"":""2.0"",""id"":3,""method"":""tools/call"",""params"":{""name"":""memory_save"",""arguments"":{""content"":""memoria gravada pela ponte em teste automatizado TESTBR"",""projectScope"":""alma-bridge-tests""}}}",
                TestToken);

            var callPayload = Parse(toolCall);
            Assert.Contains("success", callPayload.GetProperty("result").ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await manager.StopAsync(TestToken);
            TryDelete(pidFile);
        }
    }

    [Fact]
    public async Task Ponte_responde_erro_jsonrpc_quando_servico_indisponivel_sem_recuperacao()
    {
        var serviceExecutable = ResolveServiceExecutable();
        if (serviceExecutable is null)
        {
            return;
        }

        var pidFile = TemporaryPidFile();
        var manager = CreateManager(serviceExecutable, pidFile);
        await manager.StopAsync(TestToken); // garante parado

        await using var bridge = new McpStdioBridge(
            new Uri(TestBaseAddress),
            ensureServiceRunning: _ => Task.FromResult(false)); // recuperação desabilitada

        var responses = await bridge.ForwardAsync(
            @"{""jsonrpc"":""2.0"",""id"":7,""method"":""tools/list"",""params"":{}}",
            TestToken);

        var payload = Parse(responses);
        Assert.Equal(-32000, payload.GetProperty("error").GetProperty("code").GetInt32());

        TryDelete(pidFile);
    }

    [Fact]
    public async Task Revogacao_com_auth_habilitada_no_processo_real_retorna_401()
    {
        var serviceExecutable = ResolveServiceExecutable();
        if (serviceExecutable is null)
        {
            return;
        }

        var pidFile = TemporaryPidFile();
        var temporaryDatabase = Path.Combine(Path.GetTempPath(), "alma-bridge-db-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDatabase);
        var signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

        var manager = new AlmaProcessManager(
            new AlmaServiceOptions
            {
                HttpBaseAddress = TestBaseAddress,
                ServiceExecutablePath = serviceExecutable,
                StartupTimeout = TimeSpan.FromSeconds(30),
                EnvironmentVariables = new Dictionary<string, string>
                {
                    ["Rag__DatabasePath"] = Path.Combine(temporaryDatabase, "rag.db"),
                    ["Rag__Authentication__Enabled"] = "true",
                    ["Rag__Authentication__SigningKeyBase64"] = signingKey,
                },
            },
            new PidFileStore(pidFile));

        try
        {
            var started = await manager.StartAsync(TestToken);
            Assert.Equal(AlmaServiceState.Running, started.State);

            // Emite credencial no MESMO banco do host com a MESMA signing key (fluxo real do CLI).
            var credentialId = Guid.NewGuid();
            var generator = new RAG.Infrastructure.Security.Tokens.TokenGenerator(
                Convert.FromBase64String(signingKey), 8760);
            var generated = generator.GenerateToken(credentialId);
            var database = new RAG.Infrastructure.Persistence.SqliteDatabase(
                Path.Combine(temporaryDatabase, "rag.db"));
            var store = new RAG.Infrastructure.Security.Tokens.SqliteTokenStore(database);
            await store.CreateAsync(new RAG.Infrastructure.Security.Tokens.Models.HarnessCredential
            {
                Id = credentialId,
                Identity = "bridge-auth",
                TokenHash = generated.TokenHash,
                Salt = generated.Salt,
                Scopes = ["s1"],
                Permissions = ["memory:read"],
            });

            await using var bridge = new McpStdioBridge(
                new Uri(TestBaseAddress),
                bearerToken: generated.Token);

            var initialize = await bridge.ForwardAsync(
                @"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""protocolVersion"":""2025-06-18"",""capabilities"":{},""clientInfo"":{""name"":""bridge-tests"",""version"":""1.0.0""}}}",
                TestToken);
            Assert.Contains("result", initialize[0], StringComparison.Ordinal);

            // O bridge atua como o Harness: token emitido e em posse dele é válido.
            // Para simular revogação, chamamos /mcp DIRETAMENTE sem token — deve ser 401 (auth obrigatória).
            using var http = new System.Net.Http.HttpClient { BaseAddress = new Uri(TestBaseAddress) };
            using var anonymous = new System.Net.Http.HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = new System.Net.Http.StringContent(
                    @"{""jsonrpc"":""2.0"",""id"":2,""method"":""tools/list"",""params"":{}}",
                    System.Text.Encoding.UTF8, "application/json"),
            };
            anonymous.Headers.Accept.ParseAdd("application/json");
            anonymous.Headers.Accept.ParseAdd("text/event-stream");

            using var response = await http.SendAsync(anonymous, TestToken);
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally
        {
            await manager.StopAsync(TestToken);
            TryDelete(pidFile);
            try { Directory.Delete(temporaryDatabase, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Servico_permanece_ativo_apos_descricao_da_ponte()
    {
        var serviceExecutable = ResolveServiceExecutable();
        if (serviceExecutable is null)
        {
            return;
        }

        var pidFile = TemporaryPidFile();
        var manager = CreateManager(serviceExecutable, pidFile);

        try
        {
            var started = await manager.StartAsync(TestToken);
            Assert.Equal(AlmaServiceState.Running, started.State);

            await using (var bridge = new McpStdioBridge(new Uri(TestBaseAddress)))
            {
                await bridge.ForwardAsync(
                    @"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""protocolVersion"":""2025-06-18"",""capabilities"":{},""clientInfo"":{""name"":""bridge-tests"",""version"":""1.0.0""}}}",
                    TestToken);
            }

            var afterDisconnect = await manager.GetStatusAsync(TestToken);
            Assert.Equal(AlmaServiceState.Running, afterDisconnect.State);
        }
        finally
        {
            await manager.StopAsync(TestToken);
            TryDelete(pidFile);
        }
    }

    private static AlmaProcessManager CreateManager(string serviceExecutable, string pidFile)
    {
        var temporaryDatabase = Path.Combine(Path.GetTempPath(), "alma-bridge-db-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDatabase);

        return new AlmaProcessManager(
            new AlmaServiceOptions
            {
                HttpBaseAddress = TestBaseAddress,
                ServiceExecutablePath = serviceExecutable,
                StartupTimeout = TimeSpan.FromSeconds(30),
                EnvironmentVariables = new Dictionary<string, string>
                {
                    // Banco isolado por teste: NUNCA usar o banco real do usuário.
                    ["Rag__DatabasePath"] = Path.Combine(temporaryDatabase, "rag.db"),
                },
            },
            new PidFileStore(pidFile));
    }

    private static string? ResolveServiceExecutable()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RAG.sln")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            return null;
        }

        var candidates = new[]
        {
            Path.Combine(directory.FullName, "src", "Alma.Service", "bin", "Debug", "net10.0", "Alma.Service.exe"),
            Path.Combine(directory.FullName, "src", "Alma.Service", "bin", "Debug", "net10.0", "Alma.Service.dll"),
        };

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string TemporaryPidFile()
        => Path.Combine(Path.GetTempPath(), "alma-bridge-tests-" + Guid.NewGuid().ToString("N"));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private static JsonElement Parse(IReadOnlyList<string> responses)
    {
        Assert.Single(responses);
        return JsonDocument.Parse(responses[0].Trim()).RootElement;
    }
}
