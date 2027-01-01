namespace RAG.Host.Security.Configuration;

/// <summary>
/// Configuração central de autenticação/segurança do RAG Host.
/// </summary>
public sealed class RagAuthenticationOptions
{
    public const string SectionName = "Rag:Authentication";

    /// <summary>Ativa autenticação no pipeline HTTP.</summary>
    public bool Enabled { get; set; } = false;

    /// <summary>Esquema de autenticação. Atualmente suportado: "Bearer".</summary>
    public string Scheme { get; set; } = "Bearer";

    /// <summary>Expiração dos tokens (horas).</summary>
    public int TokenExpirationHours { get; set; } = 8760;

    /// <summary>Chave de assinatura (Base64, >=32 bytes). Obrigatória quando Enabled=true.</summary>
    public string? SigningKeyBase64 { get; set; }

    public string? Issuer { get; set; } = "ALMA";
    public string? Audience { get; set; } = "ALMA-MCP";

    public OriginValidationOptions OriginValidation { get; set; } = new();
    public HostValidationOptions HostValidation { get; set; } = new();
    public DnsRebindingOptions DnsRebinding { get; set; } = new();

    /// <summary>Bootstrap opcional de credenciais (sem token em claro persistido aqui).</summary>
    public Dictionary<string, HarnessCredentialConfig> PreconfiguredCredentials { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class HarnessCredentialConfig
{
    public string Identity { get; set; } = string.Empty;
    public List<string> Scopes { get; set; } = new();
    public List<string> Permissions { get; set; } = new();
}

public sealed class OriginValidationOptions
{
    /// <summary>Valida Origin quando presente (proteção browser-based). Não substitui auth.</summary>
    public bool Enabled { get; set; } = true;

    public List<string> AllowedOrigins { get; set; } = new()
    {
        "http://localhost:*",
        "http://127.0.0.1:*",
        "https://localhost:*",
        "https://127.0.0.1:*"
    };

    /// <summary>
    /// Exige Origin em métodos mutantes. Default false para compatibilidade com clientes MCP server-to-server.
    /// Habilite quando houver exposição browser-based.
    /// </summary>
    public bool RequireOriginForMutations { get; set; } = false;
}

public sealed class HostValidationOptions
{
    public bool Enabled { get; set; } = true;
    public List<string> AllowedHosts { get; set; } = new() { "localhost", "127.0.0.1", "[::1]", "::1" };
    public bool RejectInvalidHost { get; set; } = true;
}

public sealed class DnsRebindingOptions
{
    /// <summary>Proteção DNS rebinding para hosts DNS (nome -> IP privado). Literal loopback permitido se host permitido.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Faixas bloqueadas quando host DNS resolve para rede privada/local.</summary>
    public List<string> BlockedIpRanges { get; set; } = new()
    {
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "169.254.0.0/16",
        "127.0.0.0/8",
        "::1/128",
        "fc00::/7",
        "fe80::/10"
    };
}
