using MassTransit;
using MicroCommerce.Contracts.Orders;

namespace OrderService.Tests.Fakes;

/// <summary>
/// Consumidor de teste: faz o papel de um assinante de <see cref="OrderCreated"/> (como o
/// Notification Service), para o teste verificar o evento que de fato saiu pelo broker.
/// </summary>
public sealed class OrderCreatedProbe : IConsumer<OrderCreated>
{
    public Task Consume(ConsumeContext<OrderCreated> context) => Task.CompletedTask;
}
