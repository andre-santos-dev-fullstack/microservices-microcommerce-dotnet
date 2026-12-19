using System.Collections.Concurrent;

namespace NotificationService.Notifications;

/// <summary>
/// Implementação em memória, suficiente para esta versão sem banco de dados.
/// Limitação conhecida: o registro é por instância e se perde ao reiniciar o serviço.
/// Com várias réplicas, a idempotência precisaria de um armazenamento compartilhado
/// (banco do próprio serviço ou o inbox do MassTransit).
/// </summary>
internal sealed class InMemoryNotificationStore : INotificationStore
{
    // Valor null = evento reservado, ainda em processamento.
    private readonly ConcurrentDictionary<Guid, NotificationRecord?> _events = new();

    public bool TryBeginProcessing(Guid eventId) => _events.TryAdd(eventId, null);

    public void MarkAsSent(NotificationRecord record) => _events[record.EventId] = record;

    public void ReleaseProcessing(Guid eventId) =>
        _events.TryRemove(new KeyValuePair<Guid, NotificationRecord?>(eventId, null));

    public IReadOnlyList<NotificationRecord> GetRecent(int count) =>
        _events.Values
            .OfType<NotificationRecord>()
            .OrderByDescending(r => r.SentAt)
            .Take(count)
            .ToList();
}
