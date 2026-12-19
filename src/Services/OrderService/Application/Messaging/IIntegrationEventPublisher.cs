namespace OrderService.Application.Messaging;

/// <summary>
/// Publica eventos de integração. Com o outbox transacional, a publicação é gravada
/// junto com as alterações do banco e só é entregue ao broker depois do commit.
/// </summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : class;
}
