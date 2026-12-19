using CatalogService.Domain;

namespace CatalogService.Application;

/// <summary>
/// Casos de uso do catálogo. Orquestra domínio e persistência;
/// as regras de negócio ficam na entidade <see cref="Product"/>.
/// </summary>
public sealed class ProductService(IProductRepository repository, CatalogMetrics metrics, ILogger<ProductService> logger)
{
    public const int MaxPageSize = 100;

    public async Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        var product = Product.Create(request.Name, request.Description, request.Price, request.StockQuantity);

        repository.Add(product);
        await repository.SaveChangesAsync(cancellationToken);

        metrics.ProductCreated();
        logger.LogInformation("Produto {ProductId} cadastrado: {ProductName}", product.Id, product.Name);

        return ProductResponse.FromEntity(product);
    }

    public async Task<IReadOnlyList<ProductResponse>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var products = await repository.ListAsync((page - 1) * pageSize, pageSize, cancellationToken);

        return products.Select(ProductResponse.FromEntity).ToList();
    }

    public async Task<ProductResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken);

        return product is null ? null : ProductResponse.FromEntity(product);
    }

    public async Task<ProductResponse?> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return null;

        product.Update(request.Name, request.Description, request.Price);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Produto {ProductId} atualizado", product.Id);

        return ProductResponse.FromEntity(product);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return false;

        repository.Remove(product);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Produto {ProductId} excluído", id);

        return true;
    }

    public async Task<StockAvailabilityResponse?> CheckAvailabilityAsync(Guid id, int quantity, CancellationToken cancellationToken)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return null;

        return new StockAvailabilityResponse(product.Id, quantity, product.StockQuantity, product.HasStock(quantity));
    }

    public async Task<ProductResponse?> UpdateStockAsync(Guid id, UpdateStockRequest request, CancellationToken cancellationToken)
    {
        var product = await repository.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return null;

        var previous = product.StockQuantity;
        product.UpdateStock(request.Quantity);
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Estoque do produto {ProductId} alterado de {PreviousQuantity} para {NewQuantity}",
            product.Id, previous, product.StockQuantity);

        return ProductResponse.FromEntity(product);
    }
}
