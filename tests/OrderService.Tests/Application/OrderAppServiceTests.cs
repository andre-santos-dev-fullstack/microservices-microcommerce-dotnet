using System.Diagnostics.Metrics;
using MicroCommerce.Contracts.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrderService.Application;
using OrderService.Application.Catalog;
using OrderService.Domain;
using OrderService.Tests.Fakes;

namespace OrderService.Tests.Application;

public sealed class OrderAppServiceTests
{
    private const string Email = "cliente@exemplo.com";

    private readonly Guid _correlationId = Guid.NewGuid();
    private readonly FakeCatalogClient _catalog = new();
    private readonly InMemoryOrderRepository _repository = new();
    private readonly FakeEventPublisher _publisher = new();
    private readonly IMeterFactory _meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider()
        .GetRequiredService<IMeterFactory>();
    private readonly OrderAppService _service;

    public OrderAppServiceTests()
    {
        _service = new OrderAppService(
            _repository, _catalog, _publisher, new FixedCorrelationContext(_correlationId),
            new OrderMetrics(_meterFactory), NullLogger<OrderAppService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_PublishesOrderCreatedWithOrderData()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 10);

        var response = await _service.CreateAsync(
            new CreateOrderRequest(Email, [new(keyboard.Id, 2)]), CancellationToken.None);

        var published = Assert.IsType<OrderCreated>(Assert.Single(_publisher.Published));
        Assert.NotEqual(Guid.Empty, published.EventId);
        Assert.Equal(response.Id, published.OrderId);
        Assert.Equal(Email, published.CustomerEmail);
        Assert.Equal(600m, published.TotalAmount);
        Assert.Equal(response.CreatedAt, published.OrderDate);
        Assert.Equal(_correlationId, published.CorrelationId);
        Assert.Equal(OrderCreated.CurrentVersion, published.Version);
    }

    [Fact]
    public async Task CreateAsync_WhenRejected_PublishesNothing()
    {
        await Assert.ThrowsAsync<OrderRejectedException>(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(Guid.NewGuid(), 1)]), CancellationToken.None));

        Assert.Empty(_publisher.Published);
    }

    [Fact]
    public async Task CreateAsync_WithAvailableProducts_PersistsOrderUsingCatalogPrices()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 10);
        var mouse = _catalog.AddProduct("Mouse", 50m, stock: 10);

        var response = await _service.CreateAsync(
            new CreateOrderRequest(Email, [new(keyboard.Id, 2), new(mouse.Id, 1)]), CancellationToken.None);

        var stored = Assert.Single(_repository.Orders);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal("Created", response.Status);
        Assert.Equal(650m, response.TotalAmount);
        Assert.Contains(response.Items, i => i.ProductName == "Teclado" && i.UnitPrice == 300m && i.Quantity == 2);
        Assert.Equal(1, _repository.SaveChangesCalls);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownProduct_RejectsAndPersistsNothing()
    {
        var unknownId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<OrderRejectedException>(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(unknownId, 1)]), CancellationToken.None));

        Assert.Contains(ex.Errors, e => e.Contains(unknownId.ToString()));
        Assert.Empty(_repository.Orders);
    }

    [Fact]
    public async Task CreateAsync_WithInsufficientStock_RejectsAndPersistsNothing()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 1);

        var ex = await Assert.ThrowsAsync<OrderRejectedException>(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(keyboard.Id, 2)]), CancellationToken.None));

        var error = Assert.Single(ex.Errors);
        Assert.Contains("Estoque insuficiente", error);
        Assert.Empty(_repository.Orders);
    }

    [Fact]
    public async Task CreateAsync_ReportsAllProblemsAtOnce()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 1);

        var ex = await Assert.ThrowsAsync<OrderRejectedException>(() =>
            _service.CreateAsync(
                new CreateOrderRequest(Email, [new(keyboard.Id, 5), new(Guid.NewGuid(), 1)]), CancellationToken.None));

        Assert.Equal(2, ex.Errors.Count);
    }

    [Fact]
    public async Task CreateAsync_MergesRepeatedProductsBeforeCheckingStock()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 3);

        // 2 + 2 = 4 unidades, acima do estoque de 3: deve ser recusado.
        await Assert.ThrowsAsync<OrderRejectedException>(() =>
            _service.CreateAsync(
                new CreateOrderRequest(Email, [new(keyboard.Id, 2), new(keyboard.Id, 2)]), CancellationToken.None));

        // 1 + 2 = 3 unidades: cabe no estoque e vira um único item.
        var response = await _service.CreateAsync(
            new CreateOrderRequest(Email, [new(keyboard.Id, 1), new(keyboard.Id, 2)]), CancellationToken.None);

        var item = Assert.Single(response.Items);
        Assert.Equal(3, item.Quantity);
    }

    [Fact]
    public async Task CreateAsync_WhenCatalogIsUnavailable_PropagatesAndPersistsNothing()
    {
        var keyboard = _catalog.AddProduct("Teclado", 300m, stock: 10);
        _catalog.IsUnavailable = true;

        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            _service.CreateAsync(new CreateOrderRequest(Email, [new(keyboard.Id, 1)]), CancellationToken.None));

        Assert.Empty(_repository.Orders);
        Assert.Empty(_publisher.Published);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullWhenOrderDoesNotExist()
    {
        Assert.Null(await _service.GetByIdAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task CancelAsync_CancelsExistingOrder()
    {
        var order = await CreateOrderAsync();

        var response = await _service.CancelAsync(order.Id, CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal("Cancelled", response.Status);
        Assert.NotNull(response.CancelledAt);
    }

    [Fact]
    public async Task CancelAsync_WhenAlreadyCancelled_Throws()
    {
        var order = await CreateOrderAsync();
        await _service.CancelAsync(order.Id, CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() => _service.CancelAsync(order.Id, CancellationToken.None));
    }

    [Fact]
    public async Task CancelAsync_ReturnsNullWhenOrderDoesNotExist()
    {
        Assert.Null(await _service.CancelAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private async Task<OrderResponse> CreateOrderAsync()
    {
        var product = _catalog.AddProduct("Produto", 10m, stock: 10);
        return await _service.CreateAsync(new CreateOrderRequest(Email, [new(product.Id, 1)]), CancellationToken.None);
    }
}
