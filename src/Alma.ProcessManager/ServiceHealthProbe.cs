using System.Text.Json;

namespace Alma.ProcessManager;

/// <summary>Resultado de um probe de saúde do serviço.</summary>
public sealed record HealthProbeResult(bool Healthy, string? Version, string? Detail);

/// <summary>
/// Sonda o health check real do serviço via HTTP. Um processo ativo não é prova de serviço funcional.
/// </summary>
public sealed class ServiceHealthProbe : IDisposable
{
    private readonly HttpClient _httpClient;

    public ServiceHealthProbe()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(2),
        };
    }

    public async Task<HealthProbeResult> ProbeAsync(string httpBaseAddress, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                new Uri(new Uri(httpBaseAddress), "/health"),
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return new HealthProbeResult(false, null, $"health check respondeu {(int)response.StatusCode}.");
            }

            var payload = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(payload);

            var status = document.RootElement.TryGetProperty("status", out var statusElement)
                ? statusElement.GetString()
                : null;

            if (!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
            {
                return new HealthProbeResult(false, null, $"health check retornou status '{status}'.");
            }

            var version = document.RootElement.TryGetProperty("version", out var versionElement)
                ? versionElement.GetString()
                : null;

            return new HealthProbeResult(true, version, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new HealthProbeResult(false, null, "health check excedeu o timeout.");
        }
        catch (Exception exception) when (exception is HttpRequestException or UriFormatException or JsonException)
        {
            return new HealthProbeResult(false, null, $"health check indisponível: {exception.Message}");
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
