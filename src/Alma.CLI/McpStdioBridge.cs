using System.Text;
using System.Text.Json;

namespace Alma.CLI;

/// <summary>
/// Ponte STDIO → Streamable HTTP (doc, seção 7 Modo A): encaminha cada linha JSON-RPC lida do
/// stdin ao endpoint MCP do serviço central e devolve as respostas no stdout. É um proxy de
/// TRANSPORTE conforme a especificação Streamable HTTP — não cria nem interpreta protocolo.
/// Regras atendidas: stdout exclusivo do protocolo; sessão (Mcp-Session-Id) propagada;
/// notificações server→client do stream GET encaminhadas; falha de conexão dispara recuperação
/// do serviço com backoff e resposta de erro JSON-RPC ao Harness (sem derrubar a sessão dele);
/// a desconexão do Harness NÃO encerra o serviço central.
/// </summary>
public sealed class McpStdioBridge : IAsyncDisposable
{
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromSeconds(2),
    ];

    private readonly HttpClient _httpClient;
    private readonly Uri _baseAddress;
    private readonly Func<CancellationToken, Task<bool>> _ensureServiceRunning;
    private readonly SemaphoreSlim _stdoutLock = new(1, 1);
    private readonly CancellationTokenSource _disposeCancellation = new();

    private string? _sessionId;
    private Task? _serverEventStream;

    public McpStdioBridge(
        Uri baseAddress,
        Func<CancellationToken, Task<bool>>? ensureServiceRunning = null,
        string? bearerToken = null)
    {
        _baseAddress = baseAddress;
        _ensureServiceRunning = ensureServiceRunning ?? (_ => Task.FromResult(true));
        _httpClient = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };

        var token = !string.IsNullOrWhiteSpace(bearerToken)
            ? bearerToken
            : Environment.GetEnvironmentVariable("ALMA_MCP_TOKEN");

        if (!string.IsNullOrWhiteSpace(token))
        {
            _httpClient.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }
    }

    /// <summary>Lê o stdin, encaminha cada mensagem e escreve respostas no stdout até o fim do fluxo.</summary>
    public async Task<int> RunAsync(TextReader stdin, TextWriter stdout, CancellationToken cancellationToken)
    {
        while (await stdin.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            foreach (var response in await ForwardAsync(line, cancellationToken))
            {
                await WriteResponseAsync(stdout, response, cancellationToken);
            }
        }

        return 0;
    }

    /// <summary>Encaminha uma mensagem JSON-RPC e devolve as linhas de resposta (0..n).</summary>
    public async Task<IReadOnlyList<string>> ForwardAsync(string jsonRpcLine, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;

        for (var attempt = 0; attempt <= RetryDelays.Length; attempt++)
        {
            if (attempt > 0)
            {
                await _ensureServiceRunning(cancellationToken);
                await Task.Delay(RetryDelays[attempt - 1], cancellationToken);
            }

            // HttpRequestMessage não pode ser reenviado: cada tentativa constrói uma nova request.
            using var requestMessage = BuildRequest(jsonRpcLine);

            try
            {
                response = await _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                break;
            }
            catch (Exception exception) when (IsRetryable(exception) && attempt < RetryDelays.Length)
            {
                continue;
            }
            catch (Exception exception) when (IsRetryable(exception))
            {
                return [BuildTransportError(jsonRpcLine, "Serviço ALMA indisponível após recuperação automática.")];
            }
        }

        if (response is null)
        {
            return [BuildTransportError(jsonRpcLine, "Falha ao contatar o serviço ALMA.")];
        }

        using (response)
        {
            if (response.Headers.TryGetValues("Mcp-Session-Id", out var sessionIds))
            {
                _sessionId = sessionIds.FirstOrDefault();
            }

            if (response.IsSuccessStatusCode
                && response.StatusCode != System.Net.HttpStatusCode.NoContent
                && _sessionId is not null
                && _serverEventStream is null)
            {
                StartServerEventStream(stdout: null, cancellationToken);
            }

            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                return [];
            }

            if (!response.IsSuccessStatusCode)
            {
                var detail = await SafeReadAsync(response, cancellationToken);
                return [BuildTransportError(jsonRpcLine, $"Serviço respondeu {(int)response.StatusCode}. {detail}")];
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;

            if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
            {
                return await ReadEventStreamAsync(response, cancellationToken);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return string.IsNullOrWhiteSpace(body) ? [] : [body.Trim()];
        }
    }

    private HttpRequestMessage BuildRequest(string jsonRpcLine)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseAddress, "/mcp"))
        {
            Content = new StringContent(jsonRpcLine, Encoding.UTF8, "application/json"),
        };

        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");

        if (_sessionId is not null)
        {
            request.Headers.Add("Mcp-Session-Id", _sessionId);
        }

        return request;
    }

    private async Task<IReadOnlyList<string>> ReadEventStreamAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var responses = new List<string>();
        var dataBuffer = new StringBuilder();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (dataBuffer.Length > 0)
                {
                    responses.Add(dataBuffer.ToString());
                    dataBuffer.Clear();
                }
                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataBuffer.Append(line["data:".Length..].Trim());
            }
        }

        if (dataBuffer.Length > 0)
        {
            responses.Add(dataBuffer.ToString());
        }

        return responses;
    }

    /// <summary>Stream GET opcional para notificações server→client; 405/404 são aceitáveis.</summary>
    private void StartServerEventStream(TextWriter? stdout, CancellationToken cancellationToken)
    {
        _serverEventStream = Task.Run(async () =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_baseAddress, "/mcp"));
                request.Headers.Accept.ParseAdd("text/event-stream");
                if (_sessionId is not null)
                {
                    request.Headers.Add("Mcp-Session-Id", _sessionId);
                }

                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _disposeCancellation.Token);

                if (!response.IsSuccessStatusCode)
                {
                    return; // Servidor pode não expor stream de notificações (spec permite 405).
                }

                using var stream = await response.Content.ReadAsStreamAsync(_disposeCancellation.Token);
                using var reader = new StreamReader(stream);

                while (await reader.ReadLineAsync(_disposeCancellation.Token) is { } line)
                {
                    if (line.StartsWith("data:", StringComparison.Ordinal))
                    {
                        var payload = line["data:".Length..].Trim();
                        if (payload.Length > 0)
                        {
                            await WriteResponseAsync(stdout ?? new StringWriter(), payload, _disposeCancellation.Token);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
            {
                // Stream de notificações é best-effort; o ciclo de requisições POST governa a ponte.
            }
        }, _disposeCancellation.Token);
    }

    private async Task WriteResponseAsync(TextWriter stdout, string payload, CancellationToken cancellationToken)
    {
        await _stdoutLock.WaitAsync(cancellationToken);
        try
        {
            await stdout.WriteLineAsync(payload.AsMemory(), cancellationToken);
            await stdout.FlushAsync(cancellationToken);
        }
        finally
        {
            _stdoutLock.Release();
        }
    }

    private static string BuildTransportError(string jsonRpcLine, string message)
    {
        string? id = "null";

        try
        {
            using var document = JsonDocument.Parse(jsonRpcLine);
            if (document.RootElement.TryGetProperty("id", out var idElement))
            {
                id = idElement.ValueKind switch
                {
                    JsonValueKind.Number => idElement.GetRawText(),
                    JsonValueKind.String => idElement.GetRawText(),
                    JsonValueKind.Null => "null",
                    _ => "null",
                };
            }
        }
        catch (JsonException)
        {
            id = "null";
        }

        var payload = JsonSerializer.Serialize(message);
        return "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"error\":{\"code\":-32000,\"message\":" + payload + "}}";
    }

    private static async Task<string> SafeReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            return content.Length > 300 ? content[..300] : content;
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private static bool IsRetryable(Exception exception) =>
        exception is HttpRequestException or IOException or SocketExceptionShim
            || (exception is OperationCanceledException oce && !oce.CancellationToken.IsCancellationRequested);

    /// <summary>Evita depender de System.Net.Sockets direto no ponto de uso.</summary>
    private sealed class SocketExceptionShim : Exception
    {
    }

    public async ValueTask DisposeAsync()
    {
        _disposeCancellation.Cancel();
        if (_serverEventStream is not null)
        {
            try { await _serverEventStream; } catch { /* best-effort */ }
        }

        _stdoutLock.Dispose();
        _httpClient.Dispose();
        _disposeCancellation.Dispose();
        await Task.CompletedTask;
    }
}
