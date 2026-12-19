using System.Diagnostics.Metrics;

namespace CatalogService.Application;

/// <summary>Métricas de negócio do Catalog. Sem labels com IDs de produto.</summary>
public sealed class CatalogMetrics
{
    public const string MeterName = "MicroCommerce.Catalog";

    private readonly Counter<long> _productsCreated;

    public CatalogMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _productsCreated = meter.CreateCounter<long>("microcommerce.products.created", unit: "{product}",
            description: "Produtos cadastrados.");
    }

    public void ProductCreated() => _productsCreated.Add(1);
}
