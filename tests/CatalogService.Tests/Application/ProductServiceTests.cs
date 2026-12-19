using CatalogService.Application;
using CatalogService.Domain;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatalogService.Tests.Application;

public sealed class ProductServiceTests
{
    private readonly InMemoryProductRepository _repository = new();
    private readonly IMeterFactory _meterFactory = new ServiceCollection().AddMetrics().BuildServiceProvider()
        .GetRequiredService<IMeterFactory>();
    private readonly ProductService _service;

    public ProductServiceTests()
    {
        _service = new ProductService(_repository, new CatalogMetrics(_meterFactory), NullLogger<ProductService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_IncrementsProductsCreatedMetric()
    {
        using var created = new MetricCollector<long>(_meterFactory, CatalogMetrics.MeterName, "microcommerce.products.created");

        await _service.CreateAsync(new CreateProductRequest("Notebook", null, 4500m, 5), CancellationToken.None);
        await Assert.ThrowsAsync<DomainException>(() =>
            _service.CreateAsync(new CreateProductRequest("Inválido", null, 0m, 5), CancellationToken.None));

        var measurement = Assert.Single(created.GetMeasurementSnapshot());
        Assert.Equal(1, measurement.Value);
    }

    [Fact]
    public async Task CreateAsync_PersistsProductAndReturnsResponse()
    {
        var request = new CreateProductRequest("Notebook", "16 GB RAM", 4500m, 5);

        var response = await _service.CreateAsync(request, CancellationToken.None);

        var stored = Assert.Single(_repository.Products);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal("Notebook", response.Name);
        Assert.Equal(4500m, response.Price);
        Assert.Equal(5, response.StockQuantity);
        Assert.Equal(1, _repository.SaveChangesCalls);
    }

    [Fact]
    public async Task CreateAsync_WithInvalidPrice_ThrowsAndPersistsNothing()
    {
        var request = new CreateProductRequest("Notebook", null, 0m, 5);

        await Assert.ThrowsAsync<DomainException>(() => _service.CreateAsync(request, CancellationToken.None));

        Assert.Empty(_repository.Products);
        Assert.Equal(0, _repository.SaveChangesCalls);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsExistingProduct()
    {
        var product = AddProduct("Mouse", 80m, 20);

        var response = await _service.GetByIdAsync(product.Id, CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal("Mouse", response.Name);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullWhenProductDoesNotExist()
    {
        var response = await _service.GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task ListAsync_PaginatesOrderedByName()
    {
        AddProduct("C", 1m, 1);
        AddProduct("A", 1m, 1);
        AddProduct("B", 1m, 1);

        var firstPage = await _service.ListAsync(page: 1, pageSize: 2, CancellationToken.None);
        var secondPage = await _service.ListAsync(page: 2, pageSize: 2, CancellationToken.None);

        Assert.Equal(["A", "B"], firstPage.Select(p => p.Name));
        Assert.Equal(["C"], secondPage.Select(p => p.Name));
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public async Task CheckAvailabilityAsync_ReportsWhetherStockIsEnough(int requested, bool expected)
    {
        var product = AddProduct("Cadeira", 900m, 10);

        var availability = await _service.CheckAvailabilityAsync(product.Id, requested, CancellationToken.None);

        Assert.NotNull(availability);
        Assert.Equal(expected, availability.IsAvailable);
        Assert.Equal(10, availability.AvailableQuantity);
        Assert.Equal(requested, availability.RequestedQuantity);
    }

    [Fact]
    public async Task CheckAvailabilityAsync_ReturnsNullWhenProductDoesNotExist()
    {
        var availability = await _service.CheckAvailabilityAsync(Guid.NewGuid(), 1, CancellationToken.None);

        Assert.Null(availability);
    }

    [Fact]
    public async Task UpdateStockAsync_ChangesQuantity()
    {
        var product = AddProduct("Webcam", 250m, 2);

        var response = await _service.UpdateStockAsync(product.Id, new UpdateStockRequest(15), CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal(15, response.StockQuantity);
        Assert.Equal(1, _repository.SaveChangesCalls);
    }

    [Fact]
    public async Task UpdateAsync_ChangesDetails()
    {
        var product = AddProduct("Webcam", 250m, 2);

        var response = await _service.UpdateAsync(
            product.Id, new UpdateProductRequest("Webcam Full HD", "1080p", 299m), CancellationToken.None);

        Assert.NotNull(response);
        Assert.Equal("Webcam Full HD", response.Name);
        Assert.Equal(299m, response.Price);
        Assert.NotNull(response.UpdatedAt);
    }

    [Fact]
    public async Task DeleteAsync_RemovesProduct()
    {
        var product = AddProduct("Webcam", 250m, 2);

        var deleted = await _service.DeleteAsync(product.Id, CancellationToken.None);

        Assert.True(deleted);
        Assert.Empty(_repository.Products);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsFalseWhenProductDoesNotExist()
    {
        var deleted = await _service.DeleteAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.False(deleted);
    }

    private Product AddProduct(string name, decimal price, int stock)
    {
        var product = Product.Create(name, null, price, stock);
        _repository.Add(product);
        return product;
    }
}
