using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace NotificationService.Notifications;

/// <summary>
/// Span próprio do processamento da notificação. O consumo da mensagem em si já é rastreado
/// pelo MassTransit; este span fica dentro dele e isola o trabalho do serviço (e-mail e registro).
/// </summary>
public static class NotificationTelemetry
{
    public const string ActivitySourceName = "MicroCommerce.Notifications";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}

/// <summary>
/// Métricas de negócio do Notification. Eventos consumidos e falhas de consumo no nível do broker
/// vêm das métricas do MassTransit; aqui fica o resultado do processamento. Sem labels com IDs.
/// </summary>
public sealed class NotificationMetrics
{
    public const string MeterName = "MicroCommerce.Notifications";

    private readonly Counter<long> _sent;
    private readonly Counter<long> _failed;
    private readonly Counter<long> _duplicatesIgnored;
    private readonly Histogram<double> _processingDuration;

    public NotificationMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _sent = meter.CreateCounter<long>("microcommerce.notifications.sent", unit: "{notification}",
            description: "Notificações enviadas.");
        _failed = meter.CreateCounter<long>("microcommerce.notifications.failed", unit: "{attempt}",
            description: "Tentativas de notificação que falharam (cada retry conta).");
        _duplicatesIgnored = meter.CreateCounter<long>("microcommerce.notifications.duplicates_ignored", unit: "{event}",
            description: "Eventos repetidos ignorados pela idempotência.");
        _processingDuration = meter.CreateHistogram<double>("microcommerce.notifications.processing.duration", unit: "s",
            description: "Tempo de processamento de um evento OrderCreated.");
    }

    public void NotificationSent(TimeSpan duration)
    {
        _sent.Add(1);
        _processingDuration.Record(duration.TotalSeconds, new KeyValuePair<string, object?>("outcome", "sent"));
    }

    public void NotificationFailed(TimeSpan duration)
    {
        _failed.Add(1);
        _processingDuration.Record(duration.TotalSeconds, new KeyValuePair<string, object?>("outcome", "failed"));
    }

    public void DuplicateIgnored() => _duplicatesIgnored.Add(1);
}
