using MassTransit;
using OrderService.Application.Messaging;

namespace OrderService.Infrastructure.Messaging;

/// <summary>
/// Adaptador sobre o MassTransit. Com o bus outbox ativo, o <see cref="IPublishEndpoint"/> com escopo
/// grava a mensagem no <c>OrderDbContext</c>; ela só sai para o RabbitMQ após o <c>SaveChanges</c>.
/// </summary>
internal sealed class MassTransitEventPublisher(IPublishEndpoint publishEndpoint) : IIntegrationEventPublisher
{
    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken) where TEvent : class =>
        publishEndpoint.Publish(integrationEvent, cancellationToken);
}
