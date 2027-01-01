using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Configuration.Validation;

/// <summary>
/// Valida as opções de segurança na inicialização. Falha rápido se configuração inválida.
/// </summary>
public sealed class RagSecurityOptionsValidator : IValidateOptions<RagAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, RagAuthenticationOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Scheme))
        {
            failures.Add("Authentication Scheme é obrigatório.");
        }

        if (options.Enabled)
        {
            if (string.IsNullOrWhiteSpace(options.SigningKeyBase64))
            {
                // Não é falha se não houver chave - será gerada automaticamente
                // Mas avisamos se estiver em modo rede
            }

            if (options.TokenExpirationHours <= 0)
            {
                failures.Add("TokenExpirationHours deve ser maior que zero.");
            }
        }

        if (options.OriginValidation.Enabled)
        {
            if (options.OriginValidation.AllowedOrigins is null || options.OriginValidation.AllowedOrigins.Count == 0)
            {
                failures.Add("OriginValidation.Enabled = true requer ao menos uma origem em AllowedOrigins.");
            }
            else
            {
                foreach (var origin in options.OriginValidation.AllowedOrigins)
                {
                    if (!IsValidOriginPattern(origin))
                    {
                        failures.Add($"Padrão de origem inválido: '{origin}'. Use formato 'scheme://host:port' ou 'scheme://host:*'.");
                    }
                }
            }
        }

        if (options.HostValidation.Enabled)
        {
            if (options.HostValidation.AllowedHosts is null || options.HostValidation.AllowedHosts.Count == 0)
            {
                failures.Add("HostValidation.Enabled = true requer ao menos um host em AllowedHosts.");
            }
        }

        if (options.DnsRebinding.Enabled)
        {
            if (options.DnsRebinding.BlockedIpRanges is null || options.DnsRebinding.BlockedIpRanges.Count == 0)
            {
                failures.Add("DnsRebinding.Enabled = true requer ao menos um range em BlockedIpRanges.");
            }
        }

        // Valida credenciais pré-configuradas
        if (options.PreconfiguredCredentials is not null)
        {
            foreach (var kvp in options.PreconfiguredCredentials)
            {
                var cred = kvp.Value;
                if (string.IsNullOrWhiteSpace(cred.Identity))
                {
                    failures.Add($"Credencial '{kvp.Key}': Identity é obrigatório.");
                }
                if (cred.Scopes is null || cred.Scopes.Count == 0)
                {
                    failures.Add($"Credencial '{kvp.Key}': ao menos um Scope é obrigatório.");
                }
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsValidOriginPattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return false;

        // Aceita "scheme://host:port" ou "scheme://host:*"
        // Wildcard apenas na porta
        try
        {
            var uri = new Uri(pattern.Replace(":*", ":80"), UriKind.Absolute);
            return uri.Scheme is "http" or "https";
        }
        catch
        {
            return false;
        }
    }
}