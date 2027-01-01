using System.Text.Json;

namespace Alma.CLI;

/// <summary>
/// Resolve o caminho real do banco de dados do serviço: preferência pelo valor reportado
/// pelo health check (fonte da verdade), com fallback ao padrão atual do host.
/// </summary>
public static class AlmaDatabaseLocator
{
    public static async Task<string> ResolveAsync(CancellationToken cancellationToken = default)
    {
        var baseAddress = "http://127.0.0.1:5054";

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            using var response = await http.GetAsync(new Uri(new Uri(baseAddress), "/health"), cancellationToken);
            response.EnsureSuccessStatusCode();

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.TryGetProperty("databasePath", out var pathElement))
            {
                var reported = pathElement.GetString();
                if (!string.IsNullOrWhiteSpace(reported))
                {
                    return reported;
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException or UriFormatException)
        {
            // Serviço indisponível: usa o caminho padrão do host.
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RAG",
            "rag.db");
    }
}
