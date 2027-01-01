using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RAG.Host.Security.Configuration;
using RAG.Host.Security.OriginValidation;

namespace RAG.Host.Security.Middleware;

/// <summary>
/// Middleware de validação de Origin para prevenir CSRF e acesso indevido.
/// Executa ANTES da autenticação para rejeitar origens maliciosas cedo.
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
        _options = options.Value.OriginValidation;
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

        // Só valida Origin em requisições que podem causar mutação de estado
        var method = context.Request.Method;
        var isMutation = method is "POST" or "PUT" or "DELETE" or "PATCH";

        var origin = context.Request.Headers.Origin.FirstOrDefault();

        if (isMutation && _options.RequireOriginForMutations && string.IsNullOrWhiteSpace(origin))
        {
            _logger.LogWarning("Requisição {Method} {Path} rejeitada: Origin header obrigatório ausente.", method, context.Request.Path);
            context.Response.StatusCode = 403;
            await context.Response.WriteAsync("Origin header é obrigatório para esta operação.", context.RequestAborted);
            return;
        }

        if (!string.IsNullOrWhiteSpace(origin))
        {
            if (!_validator.IsAllowed(origin, _options.AllowedOrigins))
            {
                _logger.LogWarning("Requisição {Method} {Path} rejeitada: Origin '{Origin}' não permitido.", method, context.Request.Path, origin);
                context.Response.StatusCode = 403;
                await context.Response.WriteAsync($"Origem '{origin}' não autorizada.", context.RequestAborted);
                return;
            }
        }

        await _next(context);
    }
}

/// <summary>
/// Extensão para registrar o middleware no pipeline.
/// </summary>
public static class OriginValidationMiddlewareExtensions
{
    public static IApplicationBuilder UseOriginValidation(this IApplicationBuilder app)
    {
        return app.UseMiddleware<OriginValidationMiddleware>();
    }
}