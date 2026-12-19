using MassTransit;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderService.Application.Messaging;
using OrderService.Infrastructure.Data;

namespace OrderService.Infrastructure.Messaging;

internal static class MessagingExtensions
{
    public static IServiceCollection AddOrderMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var rabbitMq = configuration.GetSection("RabbitMQ").Get<RabbitMqSettings>()
            ?? throw new InvalidOperationException("Configuração 'RabbitMQ' não encontrada.");

        services.AddScoped<IIntegrationEventPublisher, MassTransitEventPublisher>();

        services.AddMassTransit(bus =>
        {
            // O broker não entra na readiness do Order: com o outbox, pedidos continuam sendo aceitos
            // com o RabbitMQ fora. O check do MassTransit avalia endpoints de recebimento, que o Order
            // não tem; o sinal de entrega do Order é o OutboxBacklogHealthCheck.
            // As tags são definidas por completo: com a lista vazia, o MassTransit aplicaria as padrão ("ready" incluída).
            bus.ConfigureHealthCheckOptions(health =>
            {
                health.Tags.Clear();
                health.Tags.Add("masstransit");
                health.MinimalFailureStatus = HealthStatus.Degraded;
            });

            // Transactional outbox: mensagens publicadas no escopo da requisição são gravadas
            // na tabela OutboxMessage, na mesma transação do pedido, e entregues depois por um
            // serviço em background. Se o RabbitMQ estiver fora, a entrega acontece quando ele voltar.
            bus.AddEntityFrameworkOutbox<OrderDbContext>(outbox =>
            {
                outbox.UsePostgres();
                outbox.UseBusOutbox();
                outbox.QueryDelay = TimeSpan.FromSeconds(1);
            });

            bus.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(rabbitMq.Host, rabbitMq.VirtualHost, host =>
                {
                    host.Username(rabbitMq.Username);
                    host.Password(rabbitMq.Password);
                });

                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }

    private sealed record RabbitMqSettings
    {
        public string Host { get; init; } = "localhost";
        public string VirtualHost { get; init; } = "/";
        public string Username { get; init; } = "microcommerce";
        public string Password { get; init; } = "microcommerce";
    }
}
