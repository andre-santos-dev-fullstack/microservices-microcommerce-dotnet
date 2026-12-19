using MassTransit;

namespace NotificationService.Consumers;

/// <summary>
/// Política de erro do consumidor: 3 novas tentativas com intervalos crescentes.
/// Esgotadas as tentativas, o MassTransit move a mensagem para a fila <c>_error</c>,
/// de onde ela pode ser inspecionada e reprocessada; nada é perdido.
/// </summary>
public sealed class OrderCreatedConsumerDefinition : ConsumerDefinition<OrderCreatedConsumer>
{
    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<OrderCreatedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.UseMessageRetry(retry => retry.Intervals(
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2)));
    }
}
