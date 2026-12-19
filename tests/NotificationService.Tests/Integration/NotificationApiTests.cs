using System.Net;
using System.Net.Http.Json;
using MassTransit;
using MassTransit.Testing;
using MicroCommerce.Contracts.Orders;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NotificationService.Consumers;
using NotificationService.Notifications;

namespace NotificationService.Tests.Integration;

/// <summary>Sobe o serviço real com o transporte em memória do MassTransit no lugar do RabbitMQ.</summary>
public sealed class NotificationApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("OpenTelemetry:OtlpEndpoint", string.Empty); // testes não exportam telemetria

        // O harness substitui a configuração do bus, então o consumidor é registrado de novo aqui.
        builder.ConfigureServices(services => services.AddMassTransitTestHarness(bus =>
        {
            bus.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("notification", includeNamespace: false));
            bus.AddConsumer<OrderCreatedConsumer, OrderCreatedConsumerDefinition>();
        }));
    }
}

public sealed class NotificationApiTests(NotificationApiFactory factory) : IClassFixture<NotificationApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task PublishedOrderCreated_AppearsInNotificationsEndpoint()
    {
        var message = new OrderCreated(
            Guid.NewGuid(), Guid.NewGuid(), "ana@exemplo.com", DateTime.UtcNow, 250m, Guid.NewGuid());

        var harness = factory.Services.GetTestHarness();
        await harness.Bus.Publish(message);
        Assert.True(await harness.GetConsumerHarness<OrderCreatedConsumer>()
            .Consumed.Any<OrderCreated>(m => m.Context.Message.EventId == message.EventId));

        var notifications = await _client.GetFromJsonAsync<List<NotificationRecord>>("/api/notifications");

        var notification = Assert.Single(notifications!, n => n.EventId == message.EventId);
        Assert.Equal("ana@exemplo.com", notification.Recipient);
        Assert.Equal(message.OrderId, notification.OrderId);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/health")]
    public async Task HealthEndpoints_ReturnHealthy(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
