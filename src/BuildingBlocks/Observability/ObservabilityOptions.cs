namespace MicroCommerce.Observability;

/// <summary>
/// O que é específico de cada serviço. O restante (OTLP, resource, ASP.NET Core, runtime, logs,
/// filtro de health checks) é igual para todos e fica em <see cref="ObservabilityExtensions"/>.
/// </summary>
public sealed class ObservabilityOptions
{
    /// <summary>Instrumenta chamadas HTTP de saída (HttpClient e o encaminhamento do YARP).</summary>
    public bool InstrumentOutgoingHttp { get; set; }

    /// <summary>
    /// Spans e métricas do Npgsql. Spans de consultas sem operação pai (polling em background)
    /// são descartados para não virarem traces isolados.
    /// </summary>
    public bool InstrumentNpgsql { get; set; }

    /// <summary>Spans e métricas nativos do MassTransit (publicação, outbox, envio e consumo).</summary>
    public bool InstrumentMassTransit { get; set; }

    /// <summary>ActivitySources próprios do serviço (spans de negócio).</summary>
    public IList<string> ActivitySources { get; } = [];

    /// <summary>Meters próprios do serviço ou de bibliotecas que ele usa (ex.: "Polly").</summary>
    public IList<string> Meters { get; } = [];
}
