using NotificationService.Notifications;

namespace NotificationService.Tests.Notifications;

public sealed class InMemoryNotificationStoreTests
{
    private readonly InMemoryNotificationStore _store = new();

    [Fact]
    public void TryBeginProcessing_SameEventTwice_OnlyFirstSucceeds()
    {
        var eventId = Guid.NewGuid();

        Assert.True(_store.TryBeginProcessing(eventId));
        Assert.False(_store.TryBeginProcessing(eventId));
    }

    [Fact]
    public void ReleaseProcessing_AllowsEventToBeProcessedAgain()
    {
        var eventId = Guid.NewGuid();
        _store.TryBeginProcessing(eventId);

        _store.ReleaseProcessing(eventId);

        Assert.True(_store.TryBeginProcessing(eventId));
    }

    [Fact]
    public void ReleaseProcessing_DoesNotRemoveCompletedNotification()
    {
        var record = NewRecord();
        _store.TryBeginProcessing(record.EventId);
        _store.MarkAsSent(record);

        _store.ReleaseProcessing(record.EventId);

        Assert.False(_store.TryBeginProcessing(record.EventId));
        Assert.Single(_store.GetRecent(10));
    }

    [Fact]
    public void GetRecent_ReturnsOnlyCompletedNotifications_MostRecentFirst()
    {
        var older = NewRecord(DateTime.UtcNow.AddMinutes(-5));
        var newer = NewRecord(DateTime.UtcNow);
        _store.TryBeginProcessing(Guid.NewGuid()); // ainda em processamento: não aparece
        _store.MarkAsSent(older);
        _store.MarkAsSent(newer);

        var recent = _store.GetRecent(10);

        Assert.Equal([newer.EventId, older.EventId], recent.Select(r => r.EventId));
    }

    private static NotificationRecord NewRecord(DateTime? sentAt = null) => new(
        Guid.NewGuid(), Guid.NewGuid(), "cliente@exemplo.com", "Pedido confirmado", 10m, Guid.NewGuid(),
        sentAt ?? DateTime.UtcNow);
}
