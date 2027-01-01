using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Middleware de validação de Host header para prevenir Host header injection e DNS rebinding.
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
        _options = options.Value.HostValidation;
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
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Host header ausente.", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = 400;
            await context.Response.WriteAsync("Host header é obrigatório.", context.RequestAborted);
            return;
        }

        if (!_options.AllowedHosts.Any(h => HostMatches(host, h)))
        {
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Host '{Host}' não permitido.", context.Request.Method, context.Request.Path, host);
            
            if (_options.RejectInvalidHost)
            {
                context.Response.StatusCode = 403;
                await context.Response.WriteAsync($"Host '{host}' não autorizado.", context.RequestAborted);
                return;
            }
        }

        await _next(context);
    }

    private static bool HostMatches(string requestHost, string allowedPattern)
    {
        // Normaliza: remove porta se presente
        var hostOnly = requestHost.Split(':')[0];

        // Wildcard subdomain: "*.example.com"
        if (allowedPattern.StartsWith("*."))
        {
            var domain = allowedPattern[2..];
            return hostOnly.EndsWith(domain, StringComparison.OrdinalIgnoreCase) && 
                   hostOnly.Length > domain.Length && 
                   hostOnly[^(domain.Length + 1)] == '.';
        }

        // Exact match (case-insensitive)
        return string.Equals(hostOnly, allowedPattern, StringComparison.OrdinalIgnoreCase);
    }
}

public static class HostValidationMiddlewareExtensions
{
    public static IApplicationBuilder UseHostValidation(this IApplicationBuilder app)
    {
        return app.UseMiddleware<HostValidationMiddleware>();
    }
}