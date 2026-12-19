using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MicroCommerce.Observability;

public static class ObservabilityExtensions
{
    private const string MassTransitSourceName = "MassTransit";

    /// <summary>
    /// Traces, métricas e logs via OpenTelemetry, exportados por OTLP para o Collector
    /// (<c>OpenTelemetry:OtlpEndpoint</c>). Sem endpoint configurado, nada é exportado (ex.: testes).
    /// </summary>
    /// <param name="serviceName">Vira <c>service.name</c>: o label "job" no Prometheus e "service_name" no Loki.</param>
    /// <param name="configure">O que é específico do serviço: instrumentações opcionais, fontes e meters próprios.</param>
    public static WebApplicationBuilder AddObservability(
        this WebApplicationBuilder builder, string serviceName, Action<ObservabilityOptions>? configure = null)
    {
        var options = new ObservabilityOptions();
        configure?.Invoke(options);

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                serviceName,
                serviceVersion: Assembly.GetEntryAssembly()?.GetName().Version?.ToString()))
            .WithTracing(tracing => ConfigureTracing(tracing, options))
            .WithMetrics(metrics => ConfigureMetrics(metrics, options))
            .WithLogging(configureBuilder: null, configureOptions: logging =>
            {
                // Escopos viram atributos do log (ex.: CorrelationId); TraceId e SpanId vêm do Activity atual.
                logging.IncludeScopes = true;
                logging.IncludeFormattedMessage = true;
            });

        var endpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
        if (!string.IsNullOrWhiteSpace(endpoint))
            openTelemetry.UseOtlpExporter(OtlpExportProtocol.Grpc, new Uri(endpoint));

        return builder;
    }

    private static void ConfigureTracing(TracerProviderBuilder tracing, ObservabilityOptions options)
    {
        // Health checks rodam a cada poucos segundos (Docker e Collector): ficam fora dos traces.
        tracing.AddAspNetCoreInstrumentation(aspNetCore => aspNetCore.Filter = context => !IsHealthCheck(context));

        if (options.InstrumentOutgoingHttp)
            tracing.AddHttpClientInstrumentation();

        if (options.InstrumentNpgsql)
        {
            tracing.AddSource(DropOrphanDatabaseSpansProcessor.NpgsqlSourceName);
            tracing.AddProcessor(new DropOrphanDatabaseSpansProcessor());
        }

        if (options.InstrumentMassTransit)
            tracing.AddSource(MassTransitSourceName);

        foreach (var source in options.ActivitySources)
            tracing.AddSource(source);
    }

    private static void ConfigureMetrics(MeterProviderBuilder metrics, ObservabilityOptions options)
    {
        metrics.AddAspNetCoreInstrumentation();
        metrics.AddRuntimeInstrumentation();

        if (options.InstrumentOutgoingHttp)
            metrics.AddHttpClientInstrumentation();

        if (options.InstrumentNpgsql)
            metrics.AddMeter(DropOrphanDatabaseSpansProcessor.NpgsqlSourceName);

        if (options.InstrumentMassTransit)
            metrics.AddMeter(MassTransitSourceName);

        foreach (var meter in options.Meters)
            metrics.AddMeter(meter);
    }

    private static bool IsHealthCheck(HttpContext context) => context.Request.Path.StartsWithSegments("/health");
}
