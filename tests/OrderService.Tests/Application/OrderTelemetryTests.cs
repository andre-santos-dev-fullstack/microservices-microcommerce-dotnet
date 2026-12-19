using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using OrderService.Application;
using OrderService.Application.Catalog;
using OrderService.Tests.Fakes;

namespace OrderService.Tests.Application;

/// <summary>Spans e métricas emitidos pelos casos de uso de pedido.</summary>
public sealed class OrderTelemetryTests : IDisposable
{
    private const string Email = "cliente@exemplo.com";

    // Raiz própria de cada teste: só os spans do mesmo TraceId contam (outros testes rodam em paralelo).
    private static readonly ActivitySource TestSource = new("OrderService.Tests");

    private readonly FakeCatalogClient _catalog = new();
    private readonly InMemoryOrderRepository _repository = new();
    private readonly IMeterFactory _meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider()
        .GetRequiredService<IMeterFactory>();
    private readonly ConcurrentQueue<Activity> _stopped = new();
    private readonly ActivityListener _listener;
    private readonly OrderAppService _service;

    public OrderTelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is OrderTelemetry.ActivitySourceName or "OrderService.Tests",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => _stopped.Enqueue(activity)
        };
        ActivitySource.AddActivityListener(_listener);

        _service = new OrderAppService(
            _repository, _catalog, new FakeEventPublisher(), new FixedCorrelationContext(Guid.NewGuid()),
            new OrderMetrics(_meterFactory), NullLogger<OrderAppService>.Instance);
    }

    public void Dispose() => _listener.Dispose();

    [Fact]
    public async Task CreateAsync_EmitsOrderCreateSpan_WithCatalogValidationAsChild()
    {
        var product = _catalog.AddProduct("Teclado", 300m, stock: 10);

        var spans = await RunTracedAsync(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(product.Id, 2)]), CancellationToken.None));

        var create = Assert.Single(spans, s => s.OperationName == "order.create");
        var validation = Assert.Single(spans, s => s.OperationName == "catalog.validate-items");
        Assert.Equal(create.SpanId, validation.ParentSpanId);
        Assert.Equal(ActivityStatusCode.Unset, create.Status);
        Assert.Equal(1, create.GetTagItem("order.item_count"));
        Assert.NotNull(create.GetTagItem("order.id"));
    }

    [Fact]
    public async Task CreateAsync_WhenRejected_MarksSpanAsError()
    {
        var spans = await RunTracedAsync(async () =>
            await Assert.ThrowsAsync<OrderRejectedException>(() =>
                _service.CreateAsync(new CreateOrderRequest(Email, [new(Guid.NewGuid(), 1)]), CancellationToken.None)));

        var create = Assert.Single(spans, s => s.OperationName == "order.create");
        Assert.Equal(ActivityStatusCode.Error, create.Status);
        Assert.Null(create.GetTagItem("order.id"));
    }

    [Fact]
    public async Task OrderMetrics_CountCreatedCancelledAndRejectedByReason()
    {
        using var created = new MetricCollector<long>(_meterFactory, OrderMetrics.MeterName, "microcommerce.orders.created");
        using var cancelled = new MetricCollector<long>(_meterFactory, OrderMetrics.MeterName, "microcommerce.orders.cancelled");
        using var rejected = new MetricCollector<long>(_meterFactory, OrderMetrics.MeterName, "microcommerce.orders.rejected");
        var product = _catalog.AddProduct("Teclado", 300m, stock: 1);

        var order = await _service.CreateAsync(new CreateOrderRequest(Email, [new(product.Id, 1)]), CancellationToken.None);
        await _service.CancelAsync(order.Id, CancellationToken.None);

        // Um pedido com os dois problemas conta uma vez para cada motivo.
        await Assert.ThrowsAsync<OrderRejectedException>(() => _service.CreateAsync(
            new CreateOrderRequest(Email, [new(product.Id, 5), new(Guid.NewGuid(), 1)]), CancellationToken.None));

        _catalog.IsUnavailable = true;
        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(product.Id, 1)]), CancellationToken.None));

        Assert.Equal(1, Assert.Single(created.GetMeasurementSnapshot()).Value);
        Assert.Equal(1, Assert.Single(cancelled.GetMeasurementSnapshot()).Value);

        var reasons = rejected.GetMeasurementSnapshot().Select(m => (string)m.Tags["reason"]!).OrderBy(r => r);
        Assert.Equal(
            [OrderMetrics.RejectionReasons.CatalogUnavailable, OrderMetrics.RejectionReasons.InsufficientStock, OrderMetrics.RejectionReasons.ProductNotFound],
            reasons);
    }

    private async Task<List<Activity>> RunTracedAsync(Func<Task> action)
    {
        ActivityTraceId traceId;
        using (var root = TestSource.StartActivity("test"))
        {
            traceId = root!.TraceId;
            await action();
        }

        return _stopped.Where(a => a.TraceId == traceId && a.Source.Name == OrderTelemetry.ActivitySourceName).ToList();
    }
}
