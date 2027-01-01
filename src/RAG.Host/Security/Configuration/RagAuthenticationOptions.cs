using System.ComponentModel.DataAnnotations;

namespace RAG.Host.Security.Configuration;

/// <summary>
/// Configurações centrais de autenticação e segurança do RAG Host.
/// Vincula-se à seção "Rag:Authentication" do appsettings.
/// </summary>
public sealed class RagAuthenticationOptions
{
    public const string SectionName = "Rag:Authentication";

    /// <summary>
    /// Ativa a autenticação no pipeline HTTP.
    /// Em modo local (loopback), pode ser false para desenvolvimento.
    /// Em rede, DEVE ser true.
    /// </summary>
    [Required]
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Estratégia de autenticação: "Bearer" (tokens opacos) ou "OAuth21" (futuro).
    /// </summary>
    [Required]
    public string Scheme { get; set; } = "Bearer";

    /// <summary>
    /// Tempo de expiração dos tokens emitidos (em horas). Padrão: 8760h (1 ano).
    /// Tokens não expiram automaticamente a menos que configurado; revogação é a mecanismo primário.
    /// </summary>
    [Range(1, 87600)]
    public int TokenExpirationHours { get; set; } = 8760;

    /// <summary>
    /// Chave secreta para assinatura/validação de tokens (Base64, min 32 bytes).
    /// Se não informada, será gerada automaticamente no primeiro start e persistida.
    /// </summary>
    public string? SigningKeyBase64 { get; set; }

    /// <summary>
    /// Emissor esperado nos tokens (para validação JWT futura).
    /// </summary>
    public string? Issuer { get; set; } = "ALMA";

    /// <summary>
    /// Audiência esperada nos tokens.
    /// </summary>
    public string? Audience { get; set; } = "ALMA-MCP";

    /// <summary>
    /// Configurações de validação de Origin.
    /// </summary>
    public OriginValidationOptions OriginValidation { get; set; } = new();

    /// <summary>
    /// Configurações de validação de Host.
    /// </summary>
    public HostValidationOptions HostValidation { get; set; } = new();

    /// <summary>
    /// Configurações de proteção contra DNS Rebinding.
    /// </summary>
    public DnsRebindingOptions DnsRebinding { get; set; } = new();

    /// <summary>
    /// Credenciais de Harnesses pré-configuradas (para bootstrap).
    /// Em produção, use o CLI `alma config token create` para gerenciar.
    /// </summary>
    public Dictionary<string, HarnessCredentialConfig> PreconfiguredCredentials { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Configuração de credencial de um Harness para bootstrap.
/// </summary>
public sealed class HarnessCredentialConfig
{
    /// <summary>
    /// Identidade amigável do Harness (ex: "opencode", "claude-code", "codex").
    /// </summary>
    [Required]
    public string Identity { get; set; } = string.Empty;

    /// <summary>
    /// Escopos/projetos autorizados para esta credencial.
    /// </summary>
    public List<string> Scopes { get; set; } = new();

    /// <summary>
    /// Permissões concedidas.
    /// </summary>
    public List<string> Permissions { get; set; } = new();

    /// <summary>
    /// Token já gerado (Base64). Se vazio, será gerado no startup.
    /// </summary>
    public string? TokenBase64 { get; set; }
}

/// <summary>
/// Opções de validação de Origin.
/// </summary>
public sealed class OriginValidationOptions
{
    /// <summary>
    /// Ativa validação de Origin. Em modo local, pode ser false.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Origens explicitamente permitidas.
    /// Exemplos: "http://localhost:3000", "https://app.example.com".
    /// Para desenvolvimento local, "http://localhost:*" e "http://127.0.0.1:*" são permitidos por padrão.
    /// </summary>
    public List<string> AllowedOrigins { get; set; } = new()
    {
        "http://localhost:*",
        "http://127.0.0.1:*",
        "https://localhost:*",
        "https://127.0.0.1:*"
    };

    /// <summary>
    /// Se true, exige que o cabeçalho Origin esteja presente em requisições mutantes (POST, PUT, DELETE, PATCH).
    /// </summary>
    public bool RequireOriginForMutations { get; set; } = true;
}

/// <summary>
/// Opções de validação de Host.
/// </summary>
public sealed class HostValidationOptions
{
    /// <summary>
    /// Ativa validação de Host.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Hosts permitidos. Suporta wildcards: "localhost", "127.0.0.1", "*.example.com".
    /// </summary>
    public List<string> AllowedHosts { get; set; } = new()
    {
        "localhost",
        "127.0.0.1",
        "[::1]"
    };

    /// <summary>
    /// Se true, rejeita requisições com Host não autorizado (403).
    /// </summary>
    public bool RejectInvalidHost { get; set; } = true;
}

/// <summary>
/// Opções de proteção contra DNS Rebinding.
/// </summary>
public sealed class DnsRebindingOptions
{
    /// <summary>
    /// Ativa proteção DNS Rebinding.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// IPs privados/RFC1918 que não devem ser acessíveis via Host header.
    /// </summary>
    public List<string> BlockedIpRanges { get; set; } = new()
    {
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "169.254.0.0/16",
        "127.0.0.0/8",
        "::1/128",
        "fe80::/10"
    };
}