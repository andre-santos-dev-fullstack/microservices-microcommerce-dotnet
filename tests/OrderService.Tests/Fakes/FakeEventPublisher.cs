using System.Collections.Concurrent;
using OrderService.Application;
using OrderService.Application.Messaging;

namespace OrderService.Tests.Fakes;

/// <summary>Publicador falso: guarda os eventos publicados para inspeção no teste.</summary>
internal sealed class FakeEventPublisher : IIntegrationEventPublisher
{
    private readonly ConcurrentQueue<object> _published = new();

    public IReadOnlyList<object> Published => _published.ToList();

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : class
    {
        _published.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FixedCorrelationContext(Guid correlationId) : ICorrelationContext
{
    public Guid CorrelationId { get; } = correlationId;
}
