using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderService.Infrastructure.Data;

namespace OrderService.Infrastructure.Messaging;

/// <summary>
/// Sinaliza eventos represados no outbox: mensagens gravadas há mais de <see cref="MaxDeliveryDelay"/>
/// e ainda não entregues ao broker (as entregues são removidas da tabela).
/// </summary>
/// <remarks>
/// É o sinal de entrega do Order. O check do MassTransit avalia endpoints de recebimento, e o Order não
/// tem nenhum (só publica pelo outbox), então uma queda do RabbitMQ não aparece nele.
/// Fica fora da readiness: com eventos represados, o Order continua aceitando pedidos.
/// </remarks>
internal sealed class OutboxBacklogHealthCheck(OrderDbContext context) : IHealthCheck
{
    public static readonly TimeSpan MaxDeliveryDelay = TimeSpan.FromSeconds(30);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext healthContext, CancellationToken cancellationToken)
    {
        var limit = DateTime.UtcNow - MaxDeliveryDelay;

        var pending = await context.Set<OutboxMessage>()
            .CountAsync(message => message.SentTime < limit, cancellationToken);

        return pending == 0
            ? HealthCheckResult.Healthy("Outbox em dia.")
            : new HealthCheckResult(
                healthContext.Registration.FailureStatus,
                $"{pending} evento(s) aguardando entrega há mais de {MaxDeliveryDelay.TotalSeconds:0} s.");
    }
}
