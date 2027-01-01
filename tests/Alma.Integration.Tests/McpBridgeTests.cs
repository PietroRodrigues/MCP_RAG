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

    private static AlmaProcessManager CreateManager(string serviceExecutable, string pidFile) =>
        new(
            new AlmaServiceOptions
            {
                HttpBaseAddress = TestBaseAddress,
                ServiceExecutablePath = serviceExecutable,
                StartupTimeout = TimeSpan.FromSeconds(30),
            },
            new PidFileStore(pidFile));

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
