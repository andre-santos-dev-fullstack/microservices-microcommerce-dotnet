using System.ComponentModel.DataAnnotations;
using CatalogService.Domain;

namespace CatalogService.Application;

public sealed record CreateProductRequest(
    [Required, StringLength(Product.NameMaxLength)] string Name,
    [StringLength(Product.DescriptionMaxLength)] string? Description,
    [Range(typeof(decimal), "0.01", "1000000000")] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity);

public sealed record UpdateProductRequest(
    [Required, StringLength(Product.NameMaxLength)] string Name,
    [StringLength(Product.DescriptionMaxLength)] string? Description,
    [Range(typeof(decimal), "0.01", "1000000000")] decimal Price);

public sealed record UpdateStockRequest(
    [Range(0, int.MaxValue)] int Quantity);

public sealed record ProductResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    int StockQuantity,
    DateTime CreatedAt,
    DateTime? UpdatedAt)
{
    public static ProductResponse FromEntity(Product product) => new(
        product.Id,
        product.Name,
        product.Description,
        product.Price,
        product.StockQuantity,
        product.CreatedAt,
        product.UpdatedAt);
}

public sealed record StockAvailabilityResponse(
    Guid ProductId,
    int RequestedQuantity,
    int AvailableQuantity,
    bool IsAvailable);
