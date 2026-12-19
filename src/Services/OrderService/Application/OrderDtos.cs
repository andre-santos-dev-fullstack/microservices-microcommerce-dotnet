using System.ComponentModel.DataAnnotations;
using OrderService.Domain;

namespace OrderService.Application;

public sealed record CreateOrderRequest(
    [Required, EmailAddress, StringLength(Order.CustomerEmailMaxLength)] string CustomerEmail,
    [Required, MinLength(1)] IReadOnlyList<CreateOrderItemRequest> Items);

public sealed record CreateOrderItemRequest(
    Guid ProductId,
    [Range(1, 1000)] int Quantity);

public sealed record OrderResponse(
    Guid Id,
    string CustomerEmail,
    string Status,
    decimal TotalAmount,
    DateTime CreatedAt,
    DateTime? CancelledAt,
    IReadOnlyList<OrderItemResponse> Items)
{
    public static OrderResponse FromEntity(Order order) => new(
        order.Id,
        order.CustomerEmail,
        order.Status.ToString(),
        order.TotalAmount,
        order.CreatedAt,
        order.CancelledAt,
        order.Items
            .Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.Subtotal))
            .ToList());
}

public sealed record OrderItemResponse(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal Subtotal);
