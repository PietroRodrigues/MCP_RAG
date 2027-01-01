using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Configuration.Validation;

/// <summary>
/// Valida opções de segurança na inicialização.
/// </summary>
public sealed class RagSecurityOptionsValidator : IValidateOptions<RagAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, RagAuthenticationOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Scheme))
            failures.Add("Authentication Scheme é obrigatório.");

        if (options.TokenExpirationHours <= 0)
            failures.Add("TokenExpirationHours deve ser maior que zero.");

        if (options.Enabled)
        {
            if (!string.Equals(options.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
                failures.Add("Quando Enabled=true, Scheme suportado atualmente é 'Bearer'.");

            if (string.IsNullOrWhiteSpace(options.SigningKeyBase64))
                failures.Add("Quando Enabled=true, SigningKeyBase64 deve ser configurado (Base64, >= 32 bytes).");
            else
            {
                try
                {
                    var key = Convert.FromBase64String(options.SigningKeyBase64);
                    if (key.Length < 32)
                        failures.Add("SigningKeyBase64 deve ter pelo menos 32 bytes (256 bits).");
                }
                catch (FormatException)
                {
                    failures.Add("SigningKeyBase64 inválido (Base64).");
                }
            }
        }

        if (options.OriginValidation.Enabled)
        {
            if (options.OriginValidation.AllowedOrigins is null || options.OriginValidation.AllowedOrigins.Count == 0)
                failures.Add("OriginValidation.Enabled=true requer ao menos uma origem em AllowedOrigins.");
            else
            {
                foreach (var origin in options.OriginValidation.AllowedOrigins)
                {
                    if (!IsValidOriginPattern(origin))
                        failures.Add($"Padrão de origem inválido: '{origin}'.");
                }
            }
        }

        if (options.HostValidation.Enabled)
        {
            if (options.HostValidation.AllowedHosts is null || options.HostValidation.AllowedHosts.Count == 0)
                failures.Add("HostValidation.Enabled=true requer ao menos um host em AllowedHosts.");
        }

        if (options.DnsRebinding.Enabled)
        {
            if (options.DnsRebinding.BlockedIpRanges is null || options.DnsRebinding.BlockedIpRanges.Count == 0)
                failures.Add("DnsRebinding.Enabled=true requer ao menos um range em BlockedIpRanges.");
        }

        if (options.PreconfiguredCredentials is not null)
        {
            foreach (var kvp in options.PreconfiguredCredentials)
            {
                var cred = kvp.Value;
                if (string.IsNullOrWhiteSpace(cred.Identity))
                    failures.Add($"Credencial '{kvp.Key}': Identity é obrigatório.");
                if (cred.Scopes is null || cred.Scopes.Count == 0)
                    failures.Add($"Credencial '{kvp.Key}': ao menos um Scope é obrigatório.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsValidOriginPattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        try
        {
            var uri = new Uri(pattern.Replace(":*", ":80", StringComparison.Ordinal), UriKind.Absolute);
            return uri.Scheme is "http" or "https";
        }
        catch
        {
            return false;
        }
    }
}
