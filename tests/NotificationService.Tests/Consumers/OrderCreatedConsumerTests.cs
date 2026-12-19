using System.Diagnostics.Metrics;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using MicroCommerce.Contracts.Orders;
using Microsoft.Extensions.DependencyInjection;
using NotificationService.Consumers;
using NotificationService.Email;
using NotificationService.Notifications;
using NotificationService.Tests.Fakes;

namespace NotificationService.Tests.Consumers;

/// <summary>
/// Testa o consumidor no pipeline real do MassTransit (transporte em memória),
/// incluindo a política de retry definida em <see cref="OrderCreatedConsumerDefinition"/>.
/// </summary>
public sealed class OrderCreatedConsumerTests : IAsyncLifetime
{
    private readonly RecordingEmailSender _emailSender = new();
    private readonly InMemoryNotificationStore _store = new();
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;

    public async Task InitializeAsync()
    {
        _provider = new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton<NotificationMetrics>()
            .AddSingleton<IEmailSender>(_emailSender)
            .AddSingleton<INotificationStore>(_store)
            .AddMassTransitTestHarness(bus => bus.AddConsumer<OrderCreatedConsumer, OrderCreatedConsumerDefinition>())
            .BuildServiceProvider(validateScopes: true);

        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    [Fact]
    public async Task Consume_SendsEmailAndRecordsNotification()
    {
        using var sent = Collector<long>("microcommerce.notifications.sent");
        using var duration = Collector<double>("microcommerce.notifications.processing.duration");
        var message = NewEvent(total: 1234.5m);

        await _harness.Bus.Publish(message);

        var consumer = _harness.GetConsumerHarness<OrderCreatedConsumer>();
        Assert.True(await consumer.Consumed.Any<OrderCreated>(m => m.Context.Message.EventId == message.EventId));

        var email = Assert.Single(_emailSender.Sent);
        Assert.Equal(message.CustomerEmail, email.To);
        Assert.Contains(message.OrderId.ToString()[..8], email.Subject);
        Assert.Contains("R$ 1.234,50", email.Body);

        var record = Assert.Single(_store.GetRecent(10));
        Assert.Equal(message.EventId, record.EventId);
        Assert.Equal(message.CorrelationId, record.CorrelationId);

        Assert.Equal(1, Sum(sent));
        Assert.Equal("sent", Assert.Single(duration.GetMeasurementSnapshot()).Tags["outcome"]);
    }

    [Fact]
    public async Task Consume_SameEventTwice_SendsOnlyOneEmail()
    {
        using var sent = Collector<long>("microcommerce.notifications.sent");
        using var duplicates = Collector<long>("microcommerce.notifications.duplicates_ignored");
        var message = NewEvent();

        // Simula a redelivery de "pelo menos uma vez": a mesma mensagem chega duas vezes.
        await _harness.Bus.Publish(message);
        await _harness.Bus.Publish(message);

        var consumer = _harness.GetConsumerHarness<OrderCreatedConsumer>();
        Assert.True(await consumer.Consumed.Any<OrderCreated>());
        await WaitUntilAsync(() => consumer.Consumed.Select<OrderCreated>().Count() == 2);

        Assert.Single(_emailSender.Sent);
        Assert.Single(_store.GetRecent(10));
        Assert.Equal(1, Sum(sent));
        Assert.Equal(1, Sum(duplicates));
    }

    [Fact]
    public async Task Consume_WhenEmailFailsOnce_RetriesAndSucceeds()
    {
        using var sent = Collector<long>("microcommerce.notifications.sent");
        using var failed = Collector<long>("microcommerce.notifications.failed");
        _emailSender.FailuresBeforeSuccess = 1;
        var message = NewEvent();

        await _harness.Bus.Publish(message);

        await WaitUntilAsync(() => _emailSender.Sent.Count == 1);
        Assert.Equal(2, _emailSender.Attempts);
        Assert.Single(_store.GetRecent(10));
        Assert.False(await _harness.Published.Any<Fault<OrderCreated>>());
        Assert.Equal(1, Sum(failed));
        Assert.Equal(1, Sum(sent));
    }

    [Fact]
    public async Task Consume_WhenEmailAlwaysFails_ExhaustsRetriesAndFaults()
    {
        using var sent = Collector<long>("microcommerce.notifications.sent");
        using var failed = Collector<long>("microcommerce.notifications.failed");
        _emailSender.FailuresBeforeSuccess = int.MaxValue;
        var message = NewEvent();

        await _harness.Bus.Publish(message);

        // Fault<T> é publicado quando as tentativas se esgotam; a mensagem vai para a fila _error.
        Assert.True(await _harness.Published.Any<Fault<OrderCreated>>(m => m.Context.Message.Message.EventId == message.EventId));
        Assert.Equal(4, _emailSender.Attempts); // 1 tentativa original + 3 retries
        Assert.Empty(_store.GetRecent(10));

        // A reserva foi liberada: uma reentrega futura (ex.: reprocessar a _error) ainda pode notificar.
        Assert.True(_store.TryBeginProcessing(message.EventId));

        // Cada tentativa que falha conta; nenhuma notificação enviada.
        Assert.Equal(4, Sum(failed));
        Assert.Equal(0, Sum(sent));
    }

    private MetricCollector<T> Collector<T>(string instrument) where T : struct =>
        new(_provider.GetRequiredService<IMeterFactory>(), NotificationMetrics.MeterName, instrument);

    private static long Sum(MetricCollector<long> collector) => collector.GetMeasurementSnapshot().Sum(m => m.Value);

    private static OrderCreated NewEvent(decimal total = 99.9m) => new(
        EventId: Guid.NewGuid(),
        OrderId: Guid.NewGuid(),
        CustomerEmail: "cliente@exemplo.com",
        OrderDate: DateTime.UtcNow,
        TotalAmount: total,
        CorrelationId: Guid.NewGuid());

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Condição não atendida em 10 s.");
            await Task.Delay(50);
        }
    }
}
