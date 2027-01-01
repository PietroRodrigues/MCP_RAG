using Microsoft.Extensions.Options;
using RAG.Host.Configuration;

namespace RAG.Host.Security.Configuration.Validation;

/// <summary>
/// Valida a configuração de rede no startup (Fase 7). O modo LAN é opção explícita e NUNCA
/// sobe inseguro: exige interface definida, certificado HTTPS existente e é cruzado com a
/// autenticação no guard do host.
/// </summary>
public sealed class RagNetworkOptionsValidator : IValidateOptions<RagNetworkOptions>
{
    public ValidateOptionsResult Validate(string? name, RagNetworkOptions options)
    {
        var failures = new List<string>();

        var mode = options.Mode?.Trim().ToLowerInvariant();

        if (mode is not ("local" or "lan"))
        {
            failures.Add("Network:Mode deve ser 'local' ou 'lan'.");
            return ValidateOptionsResult.Fail(failures);
        }

        if (options.Port is < 1 or > 65535)
        {
            failures.Add("Network:Port deve estar entre 1 e 65535.");
        }

        if (mode == "lan")
        {
            if (string.IsNullOrWhiteSpace(options.Host))
            {
                failures.Add("Network:Mode='lan' exige Network:Host com o IP da interface (0.0.0.0 não é aceito como padrão seguro; declare explicitamente se realmente desejar escutar em todas as interfaces).");
            }

            if (string.IsNullOrWhiteSpace(options.HttpsCertificatePath))
            {
                failures.Add("Network:Mode='lan' exige HTTPS: informe Network:HttpsCertificatePath (PFX).");
            }
            else if (!File.Exists(options.HttpsCertificatePath))
            {
                failures.Add($"Network:HttpsCertificatePath não encontrado: {options.HttpsCertificatePath}");
            }

            if (options.RateLimitPerSecond <= 0)
            {
                failures.Add("Network:RateLimitPerSecond deve ser maior que zero.");
            }

            if (options.RateLimitBurst < options.RateLimitPerSecond)
            {
                failures.Add("Network:RateLimitBurst deve ser >= RateLimitPerSecond.");
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
