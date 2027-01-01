using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Validação de Host header (mitiga Host header injection / DNS rebinding).
/// </summary>
public sealed class HostValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly HostValidationOptions _options;
    private readonly ILogger<HostValidationMiddleware> _logger;

    public HostValidationMiddleware(
        RequestDelegate next,
        IOptions<RagAuthenticationOptions> options,
        ILogger<HostValidationMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _options = options?.Value.HostValidation ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled)
        {
            await _next(context);
            return;
        }

        var host = context.Request.Host.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Host ausente.", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Host header é obrigatório.", context.RequestAborted);
            return;
        }

        var hostOnly = NormalizeHost(host);
        var allowed = _options.AllowedHosts?.Any(h => HostMatches(hostOnly, h)) == true;
        if (!allowed)
        {
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Host não permitido.", context.Request.Method, context.Request.Path);
            if (_options.RejectInvalidHost)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync("Host não autorizado.", context.RequestAborted);
                return;
            }
        }

        await _next(context);
    }

    private static string NormalizeHost(string host)
    {
        var h = host.Trim().TrimEnd('.');
        if (h.StartsWith('[') && h.EndsWith(']'))
            h = h[1..^1];
        return h;
    }

    private static bool HostMatches(string requestHost, string allowedPattern)
    {
        if (string.IsNullOrWhiteSpace(allowedPattern)) return false;
        var pattern = NormalizeHost(allowedPattern);

        if (pattern.StartsWith("*.", StringComparison.Ordinal))
        {
            var domain = pattern[2..];
            return requestHost.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(requestHost, domain, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(requestHost, pattern, StringComparison.OrdinalIgnoreCase);
    }
}
