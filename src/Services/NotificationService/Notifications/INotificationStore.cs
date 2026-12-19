namespace NotificationService.Notifications;

public sealed record NotificationRecord(
    Guid EventId,
    Guid OrderId,
    string Recipient,
    string Subject,
    decimal TotalAmount,
    Guid CorrelationId,
    DateTime SentAt);

/// <summary>
/// Registro das notificações processadas. Também garante a idempotência do consumidor:
/// um mesmo <c>EventId</c> só é processado uma vez.
/// </summary>
public interface INotificationStore
{
    /// <summary>Reserva o evento para processamento. Retorna <c>false</c> se ele já foi (ou está sendo) processado.</summary>
    bool TryBeginProcessing(Guid eventId);

    /// <summary>Marca o evento como concluído, registrando a notificação enviada.</summary>
    void MarkAsSent(NotificationRecord record);

    /// <summary>Libera a reserva após uma falha, para que uma nova tentativa possa processar o evento.</summary>
    void ReleaseProcessing(Guid eventId);

    IReadOnlyList<NotificationRecord> GetRecent(int count);
}
