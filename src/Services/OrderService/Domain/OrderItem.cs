namespace OrderService.Domain;

/// <summary>
/// Item do pedido. Guarda um snapshot do nome e do preço no momento da compra:
/// alterações posteriores no catálogo não mudam pedidos já registrados.
/// </summary>
public sealed class OrderItem
{
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal Subtotal => UnitPrice * Quantity;

    // Usado pelo EF Core.
    private OrderItem() { }

    internal OrderItem(Guid orderId, Guid productId, string productName, decimal unitPrice, int quantity)
    {
        if (productId == Guid.Empty)
            throw new DomainException("O produto do item é obrigatório.");

        if (string.IsNullOrWhiteSpace(productName))
            throw new DomainException("O nome do produto do item é obrigatório.");

        if (unitPrice <= 0)
            throw new DomainException("O preço unitário deve ser maior que zero.");

        if (quantity <= 0)
            throw new DomainException("A quantidade do item deve ser maior que zero.");

        Id = Guid.NewGuid();
        OrderId = orderId;
        ProductId = productId;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }
}
