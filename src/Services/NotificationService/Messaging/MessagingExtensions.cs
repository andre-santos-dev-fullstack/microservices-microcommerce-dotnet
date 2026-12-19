using MassTransit;
using NotificationService.Consumers;

namespace NotificationService.Messaging;

internal static class MessagingExtensions
{
    public static IServiceCollection AddNotificationMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var rabbitMq = configuration.GetSection("RabbitMQ").Get<RabbitMqSettings>()
            ?? throw new InvalidOperationException("Configuração 'RabbitMQ' não encontrada.");

        services.AddMassTransit(bus =>
        {
            // Consumir eventos é a única função do serviço: sem o broker, ele não está pronto.
            bus.ConfigureHealthCheckOptions(health => health.Tags.Add(HealthTags.Ready));

            // Filas com prefixo do serviço: "notification-order-created".
            bus.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("notification", includeNamespace: false));
            bus.AddConsumer<OrderCreatedConsumer, OrderCreatedConsumerDefinition>();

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
