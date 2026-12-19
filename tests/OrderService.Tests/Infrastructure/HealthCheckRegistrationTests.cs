using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OrderService.Infrastructure;

namespace OrderService.Tests.Infrastructure;

/// <summary>
/// Garante o que entra na readiness do Order com a configuração real de infraestrutura
/// (o harness dos testes de integração substitui a configuração do MassTransit).
/// </summary>
public sealed class HealthCheckRegistrationTests
{
    [Fact]
    public async Task Database_IsRequiredForReadiness()
    {
        var database = Assert.Single(await BuildRegistrationsAsync(), r => r.Name == "order-db");

        Assert.Contains(HealthTags.Ready, database.Tags);
    }

    [Fact]
    public async Task Broker_IsNotRequiredForReadiness_AndFailsAsDegraded()
    {
        // Com o outbox, o Order aceita pedidos mesmo com o RabbitMQ fora: o broker não pode tirá-lo do ar.
        var broker = Assert.Single(await BuildRegistrationsAsync(), r => r.Name.Contains("masstransit", StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(HealthTags.Ready, broker.Tags);
        Assert.Equal(HealthStatus.Degraded, broker.FailureStatus);
    }

    [Fact]
    public async Task OutboxBacklog_IsNotRequiredForReadiness_AndFailsAsDegraded()
    {
        // Eventos represados são um alerta, não motivo para parar de aceitar pedidos.
        var outbox = Assert.Single(await BuildRegistrationsAsync(), r => r.Name == "order-outbox");

        Assert.DoesNotContain(HealthTags.Ready, outbox.Tags);
        Assert.Equal(HealthStatus.Degraded, outbox.FailureStatus);
    }

    private static async Task<IReadOnlyList<HealthCheckRegistration>> BuildRegistrationsAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OrderDb"] = "Host=localhost;Database=test",
                ["Services:Catalog:BaseUrl"] = "http://catalog.test/",
                ["RabbitMQ:Host"] = "localhost"
            })
            .Build();

        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddOrderInfrastructure(configuration)
            .BuildServiceProvider();

        return provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations.ToList();
    }
}
