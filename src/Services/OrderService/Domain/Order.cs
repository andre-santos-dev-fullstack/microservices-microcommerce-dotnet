using System.Net.Mail;

namespace OrderService.Domain;

/// <summary>Linha validada contra o catálogo, usada para montar o pedido.</summary>
public sealed record OrderLine(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);

public sealed class Order
{
    public const int CustomerEmailMaxLength = 254;

    private readonly List<OrderItem> _items = [];

    public Guid Id { get; private set; }
    public string CustomerEmail { get; private set; } = string.Empty;
    public OrderStatus Status { get; private set; }
    public decimal TotalAmount { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();

    // Usado pelo EF Core.
    private Order() { }

    public static Order Create(string customerEmail, IReadOnlyCollection<OrderLine> lines)
    {
        if (string.IsNullOrWhiteSpace(customerEmail)
            || customerEmail.Length > CustomerEmailMaxLength
            || !MailAddress.TryCreate(customerEmail, out _))
            throw new DomainException("O e-mail do cliente é inválido.");

        if (lines.Count == 0)
            throw new DomainException("O pedido deve ter pelo menos um item.");

        if (lines.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new DomainException("O pedido não pode repetir o mesmo produto em itens diferentes.");

        var order = new Order
        {
            Id = Guid.NewGuid(),
            CustomerEmail = customerEmail.Trim(),
            Status = OrderStatus.Created,
            CreatedAt = DateTime.UtcNow
        };

        foreach (var line in lines)
            order._items.Add(new OrderItem(order.Id, line.ProductId, line.ProductName, line.UnitPrice, line.Quantity));

        order.TotalAmount = order._items.Sum(i => i.Subtotal);

        return order;
    }

    public void Cancel()
    {
        if (Status == OrderStatus.Cancelled)
            throw new DomainException("O pedido já está cancelado.");

        Status = OrderStatus.Cancelled;
        CancelledAt = DateTime.UtcNow;
    }
}
