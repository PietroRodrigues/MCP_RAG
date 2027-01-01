using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.Tokens;

namespace RAG.Host.Security.Authentication;

/// <summary>
/// Handler de autenticação para tokens de Harness (Bearer tokens opacos).
/// Valida via TokenValidator e cria ClaimsPrincipal com identidade e permissões.
/// </summary>
public sealed class HarnessAuthenticationHandler : AuthenticationHandler<HarnessAuthenticationOptions>
{
    private readonly TokenValidator _tokenValidator;

    public HarnessAuthenticationHandler(
        IOptionsMonitor<HarnessAuthenticationOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        ISystemClock clock,
        TokenValidator tokenValidator)
        : base(options, logger, encoder, clock)
    {
        _tokenValidator = tokenValidator ?? throw new ArgumentNullException(nameof(tokenValidator));
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Se autenticação não está habilitada globalmente, não autentica (permite anônimo se configurado)
        if (!Options.Enabled)
        {
            return AuthenticateResult.NoResult();
        }

        // Tenta extrair token do header Authorization
        if (!Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            return AuthenticateResult.Fail("Authorization header ausente.");
        }

        var token = authHeader.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return AuthenticateResult.Fail("Token não fornecido.");
        }

        // Valida token
        var claims = await _tokenValidator.ValidateAsync(token, Context.RequestAborted);

        if (claims is null)
        {
            return AuthenticateResult.Fail("Token inválido, expirado ou revogado.");
        }

        // Cria ClaimsPrincipal
        var identity = new ClaimsIdentity(Scheme.Name);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, claims.CredentialId.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Name, claims.Identity));
        
        foreach (var scope in claims.Scopes)
        {
            identity.AddClaim(new Claim("scope", scope));
        }

        foreach (var permission in claims.Permissions)
        {
            identity.AddClaim(new Claim("permission", permission));
        }

        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        return AuthenticateResult.Success(ticket);
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 401;
        Response.Headers.WWWAuthenticate = $"{Options.Scheme} realm=\"ALMA MCP\"";
        await base.HandleChallengeAsync(properties);
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 403;
        await base.HandleForbiddenAsync(properties);
    }
}

/// <summary>
/// Opções do esquema de autenticação Harness.
/// </summary>
public sealed class HarnessAuthenticationOptions : AuthenticationSchemeOptions
{
    public const string DefaultScheme = "HarnessBearer";

    /// <summary>
    /// Ativa este esquema de autenticação.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Nome do esquema (ex: "Bearer", "HarnessBearer").
    /// </summary>
    public string Scheme { get; set; } = DefaultScheme;
}