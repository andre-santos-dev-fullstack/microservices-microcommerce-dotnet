using System.Diagnostics;
using System.Globalization;
using MassTransit;
using MicroCommerce.Contracts.Orders;
using NotificationService.Email;
using NotificationService.Notifications;

namespace NotificationService.Consumers;

/// <summary>
/// Consome <see cref="OrderCreated"/> e envia a confirmação do pedido ao cliente.
/// Idempotente: o mesmo <c>EventId</c> entregue mais de uma vez gera um único e-mail.
/// </summary>
public sealed class OrderCreatedConsumer(
    INotificationStore store,
    IEmailSender emailSender,
    NotificationMetrics metrics,
    ILogger<OrderCreatedConsumer> logger) : IConsumer<OrderCreated>
{
    // Formato explícito: o projeto usa InvariantGlobalization, sem dados de cultura pt-BR.
    private static readonly NumberFormatInfo Brl = new()
    {
        CurrencySymbol = "R$",
        CurrencyDecimalSeparator = ",",
        CurrencyGroupSeparator = ".",
        CurrencyPositivePattern = 2 // "R$ 1.234,56"
    };

    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var message = context.Message;
        var startedAt = Stopwatch.GetTimestamp();

        // Filho do span de consumo do MassTransit, que por sua vez continua o trace do pedido.
        using var activity = NotificationTelemetry.ActivitySource.StartActivity("notification.process");
        activity?.SetTag("messaging.message.id", message.EventId.ToString());
        activity?.SetTag("order.id", message.OrderId.ToString());
        activity?.SetTag("correlation.id", message.CorrelationId.ToString());
        activity?.SetTag("notification.attempt", context.GetRetryAttempt() + 1);

        using var _ = logger.BeginScope(
            "CorrelationId:{CorrelationId} EventId:{EventId} OrderId:{OrderId}",
            message.CorrelationId, message.EventId, message.OrderId);

        logger.LogInformation(
            "OrderCreated v{Version} recebido (tentativa {Attempt})", message.Version, context.GetRetryAttempt() + 1);

        if (!store.TryBeginProcessing(message.EventId))
        {
            metrics.DuplicateIgnored();
            activity?.SetTag("notification.duplicate", true);
            logger.LogInformation("Evento {EventId} já processado; ignorado para não duplicar a notificação", message.EventId);
            return;
        }

        try
        {
            var email = BuildEmail(message);
            await emailSender.SendAsync(email, context.CancellationToken);

            store.MarkAsSent(new NotificationRecord(
                message.EventId, message.OrderId, email.To, email.Subject,
                message.TotalAmount, message.CorrelationId, DateTime.UtcNow));

            metrics.NotificationSent(Stopwatch.GetElapsedTime(startedAt));
            logger.LogInformation("Notificação do pedido {OrderId} concluída", message.OrderId);
        }
        catch (Exception ex)
        {
            // Libera o evento para a próxima tentativa; a exceção segue para a política de retry.
            store.ReleaseProcessing(message.EventId);
            metrics.NotificationFailed(Stopwatch.GetElapsedTime(startedAt));
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogWarning(ex, "Falha ao notificar o pedido {OrderId}", message.OrderId);
            throw;
        }
    }

    private static EmailMessage BuildEmail(OrderCreated message)
    {
        var shortId = message.OrderId.ToString()[..8];
        var total = message.TotalAmount.ToString("C", Brl);

        return new EmailMessage(
            To: message.CustomerEmail,
            Subject: $"Pedido {shortId} confirmado",
            Body: $"Recebemos seu pedido {message.OrderId} em {message.OrderDate:dd/MM/yyyy HH:mm} (UTC), no valor de {total}.");
    }
}
