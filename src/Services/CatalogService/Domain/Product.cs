namespace CatalogService.Domain;

public sealed class Product
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    // Usado pelo EF Core.
    private Product() { }

    public static Product Create(string name, string? description, decimal price, int stockQuantity)
    {
        var product = new Product
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTime.UtcNow
        };

        product.SetDetails(name, description, price);
        product.SetStock(stockQuantity);

        return product;
    }

    public void Update(string name, string? description, decimal price)
    {
        SetDetails(name, description, price);
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateStock(int quantity)
    {
        SetStock(quantity);
        UpdatedAt = DateTime.UtcNow;
    }

    public bool HasStock(int requestedQuantity)
    {
        if (requestedQuantity <= 0)
            throw new DomainException("A quantidade solicitada deve ser maior que zero.");

        return StockQuantity >= requestedQuantity;
    }

    private void SetDetails(string name, string? description, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("O nome do produto é obrigatório.");

        if (name.Length > NameMaxLength)
            throw new DomainException($"O nome do produto deve ter no máximo {NameMaxLength} caracteres.");

        if (description?.Length > DescriptionMaxLength)
            throw new DomainException($"A descrição deve ter no máximo {DescriptionMaxLength} caracteres.");

        if (price <= 0)
            throw new DomainException("O preço deve ser maior que zero.");

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Price = price;
    }

    private void SetStock(int quantity)
    {
        if (quantity < 0)
            throw new DomainException("O estoque não pode ser negativo.");

        StockQuantity = quantity;
    }
}
