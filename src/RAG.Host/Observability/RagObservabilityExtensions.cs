using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RAG.Host.Configuration;

namespace RAG.Host.Observability;

/// <summary>
/// Registro de observabilidade com OpenTelemetry (seção 3 do ArquiteturaBase).
/// O método é reutilizável para permitir verificação em testes de composição.
/// </summary>
public static class RagObservabilityExtensions
{
    /// <summary>
    /// Registra traces e métricas com exporter OTLP quando a observabilidade está ativada.
    /// Desativada, não registra nenhum serviço, evitando dependência de coletador local.
    /// </summary>
    public static IServiceCollection AddRagObservability(this IServiceCollection services, RagObservabilityOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddSource(RagDiagnostics.ActivitySourceName)
                .AddOtlpExporter(exporter => exporter.Endpoint = new Uri(options.OtlpEndpoint)))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddMeter(RagDiagnostics.MeterName)
                .AddOtlpExporter(exporter => exporter.Endpoint = new Uri(options.OtlpEndpoint)));

        return services;
    }
}
