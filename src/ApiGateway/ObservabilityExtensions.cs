using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ApiGateway;

public static class ObservabilityExtensions
{
    public const string ServiceName = "api-gateway";

    /// <summary>
    /// Traces, métricas e logs via OpenTelemetry, exportados por OTLP para o Collector
    /// (<c>OpenTelemetry:OtlpEndpoint</c>). Sem endpoint configurado, nada é exportado.
    /// </summary>
    /// <remarks>
    /// O span de entrada (ASP.NET Core) e o de saída (HttpClient, usado pelo encaminhamento do YARP)
    /// formam o primeiro trecho do trace; o <c>traceparent</c> segue no request encaminhado.
    /// </remarks>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                ServiceName,
                serviceVersion: typeof(ObservabilityExtensions).Assembly.GetName().Version?.ToString()))
            .WithTracing(tracing => tracing
                // Health checks rodam a cada poucos segundos (Docker e Collector): ficam fora dos traces.
                .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsHealthCheck(context))
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation())
            .WithLogging(configureBuilder: null, configureOptions: options =>
            {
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
