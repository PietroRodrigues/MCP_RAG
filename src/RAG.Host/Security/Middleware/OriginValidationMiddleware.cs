using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.OriginValidation;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Validação de Origin para proteção browser-based. Não substitui autenticação.
/// Para clientes MCP server-to-server sem Origin, não exige header por padrão.
/// </summary>
public sealed class OriginValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly OriginValidationOptions _options;
    private readonly IOriginValidator _validator;
    private readonly ILogger<OriginValidationMiddleware> _logger;

    public OriginValidationMiddleware(
        RequestDelegate next,
        IOptions<RagAuthenticationOptions> options,
        IOriginValidator validator,
        ILogger<OriginValidationMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _options = options?.Value.OriginValidation ?? throw new ArgumentNullException(nameof(options));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled)
        {
            await _next(context);
            return;
        }

        var method = context.Request.Method;
        var isMutation = method is "POST" or "PUT" or "DELETE" or "PATCH";
        var origin = context.Request.Headers.Origin.FirstOrDefault();

        if (string.IsNullOrWhiteSpace(origin))
        {
            // Compatibilidade MCP: clientes não-browser frequentemente não enviam Origin.
            if (isMutation && _options.RequireOriginForMutations)
            {
                _logger.LogWarning("Requisição {Method} {Path} sem Origin rejeitada por política.", method, context.Request.Path);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync("Origin header obrigatório por configuração.", context.RequestAborted);
                return;
            }

            await _next(context);
            return;
        }

        if (!_validator.IsAllowed(origin, _options.AllowedOrigins))
        {
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Origin não permitida.", method, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync("Origem não autorizada.", context.RequestAborted);
            return;
        }

        await _next(context);
    }
}
