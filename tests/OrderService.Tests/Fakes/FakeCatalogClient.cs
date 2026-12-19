using System.Collections.Concurrent;
using OrderService.Application.Catalog;

namespace OrderService.Tests.Fakes;

/// <summary>Catálogo falso: produtos e estoques configurados pelo próprio teste.</summary>
public sealed class FakeCatalogClient : ICatalogClient
{
    private readonly ConcurrentDictionary<Guid, (CatalogProduct Product, int Stock)> _products = new();

    /// <summary>Simula o Catalog Service fora do ar.</summary>
    public bool IsUnavailable { get; set; }

    public CatalogProduct AddProduct(string name, decimal price, int stock)
    {
        var product = new CatalogProduct(Guid.NewGuid(), name, price);
        _products[product.Id] = (product, stock);
        return product;
    }

    public Task<CatalogProduct?> GetProductAsync(Guid productId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();

        return Task.FromResult(_products.TryGetValue(productId, out var entry) ? entry.Product : null);
    }

    public Task<CatalogAvailability?> CheckAvailabilityAsync(Guid productId, int quantity, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();

        if (!_products.TryGetValue(productId, out var entry))
            return Task.FromResult<CatalogAvailability?>(null);

        return Task.FromResult<CatalogAvailability?>(
            new CatalogAvailability(productId, quantity, entry.Stock, entry.Stock >= quantity));
    }

    private void ThrowIfUnavailable()
    {
        if (IsUnavailable)
            throw new CatalogUnavailableException("Catalog fora do ar (simulado).");
    }
}
