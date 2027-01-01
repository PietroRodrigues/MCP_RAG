using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Infrastructure.Security.Tokens;

namespace RAG.Host.Security.Authentication;

/// <summary>
/// Autenticação por token opaco de Harness (Bearer).
/// A identidade efetiva vem exclusivamente das claims validadas no servidor.
/// </summary>
public sealed class HarnessAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "HarnessBearer";

    private readonly TokenValidator _tokenValidator;
    private readonly IOptionsMonitor<RagAuthenticationOptions> _authOptions;

    public HarnessAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TokenValidator tokenValidator,
        IOptionsMonitor<RagAuthenticationOptions> authOptions)
        : base(options, logger, encoder)
    {
        _tokenValidator = tokenValidator ?? throw new ArgumentNullException(nameof(tokenValidator));
        _authOptions = authOptions ?? throw new ArgumentNullException(nameof(authOptions));
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var options = _authOptions.CurrentValue;
        if (!options.Enabled)
            return AuthenticateResult.NoResult();

        if (!Request.Headers.TryGetValue("Authorization", out var authHeader))
            return AuthenticateResult.Fail("Authorization header ausente.");

        var raw = authHeader.ToString();
        var claims = await _tokenValidator.ValidateAsync(raw, Context.RequestAborted);
        if (claims is null)
            return AuthenticateResult.Fail("Token inválido, expirado ou revogado.");

        var identity = new ClaimsIdentity(SchemeName);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, claims.CredentialId.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Name, claims.Identity));
        identity.AddClaim(new Claim("identity", claims.Identity));

        foreach (var scope in claims.Scopes.Distinct(StringComparer.OrdinalIgnoreCase))
            identity.AddClaim(new Claim("scope", scope));

        foreach (var permission in claims.Permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            identity.AddClaim(new Claim("permission", permission));

        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return AuthenticateResult.Success(ticket);
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer realm=\"ALMA-MCP\"";
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}

