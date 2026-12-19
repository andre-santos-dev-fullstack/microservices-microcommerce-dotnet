using CatalogService.Application;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CatalogService.Observability;

public static class ObservabilityExtensions
{
    public const string ServiceName = "catalog-service";

    /// <summary>
    /// Traces, métricas e logs via OpenTelemetry, exportados por OTLP para o Collector
    /// (<c>OpenTelemetry:OtlpEndpoint</c>). Sem endpoint configurado, nada é exportado.
    /// </summary>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<CatalogMetrics>();

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                ServiceName,
                serviceVersion: typeof(ObservabilityExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing => tracing
                // Health checks rodam a cada poucos segundos (Docker e Collector): ficam fora dos traces.
                .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsHealthCheck(context))
                .AddSource("Npgsql"))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Npgsql")
                .AddMeter(CatalogMetrics.MeterName))
            .WithLogging(configureBuilder: null, configureOptions: options =>
            {
                // Escopos viram atributos do log; TraceId e SpanId vêm do Activity atual.
                options.IncludeScopes = true;
                options.IncludeFormattedMessage = true;
            });

        var endpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
        if (!string.IsNullOrWhiteSpace(endpoint))
            openTelemetry.UseOtlpExporter(OtlpExportProtocol.Grpc, new Uri(endpoint));

        return builder;
    }

    private static bool IsHealthCheck(HttpContext context) => context.Request.Path.StartsWithSegments("/health");
}
