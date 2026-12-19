using MassTransit;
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
