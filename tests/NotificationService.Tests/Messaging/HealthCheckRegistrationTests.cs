using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using NotificationService.Messaging;

namespace NotificationService.Tests.Messaging;

/// <summary>
/// Garante o que entra na readiness do Notification com a configuração real de mensageria
/// (o harness dos testes de integração substitui a configuração do MassTransit).
/// </summary>
public sealed class HealthCheckRegistrationTests
{
    [Fact]
    public async Task Broker_IsRequiredForReadiness()
    {
        // Consumir eventos é a única função do serviço: sem o broker, ele não está pronto.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RabbitMQ:Host"] = "localhost" })
            .Build();

        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddNotificationMessaging(configuration)
            .BuildServiceProvider();

        var registrations = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        var broker = Assert.Single(registrations, r => r.Name.Contains("masstransit", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(HealthTags.Ready, broker.Tags);
    }
}
