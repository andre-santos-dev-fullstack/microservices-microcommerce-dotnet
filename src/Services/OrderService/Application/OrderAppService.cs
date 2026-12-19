using MicroCommerce.Contracts.Orders;
using OrderService.Application.Catalog;
using OrderService.Application.Messaging;
using OrderService.Domain;

namespace OrderService.Application;

/// <summary>
/// Casos de uso de pedidos. Valida cada item no Catalog Service (existência, preço e estoque)
/// antes de registrar o pedido, e publica <see cref="OrderCreated"/> ao registrá-lo.
/// </summary>
public sealed class OrderAppService(
    IOrderRepository repository,
    ICatalogClient catalogClient,
    IIntegrationEventPublisher eventPublisher,
    ICorrelationContext correlationContext,
    ILogger<OrderAppService> logger)
{
    public const int MaxPageSize = 100;

    public async Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        // Itens repetidos do mesmo produto viram uma linha só, com as quantidades somadas.
        var requestedItems = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .ToList();

        var lines = new List<OrderLine>();
        var errors = new List<string>();

        foreach (var (productId, quantity) in requestedItems)
        {
            if (productId == Guid.Empty)
            {
                errors.Add("Item sem produto informado.");
                continue;
            }

            var product = await catalogClient.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                errors.Add($"Produto {productId} não encontrado no catálogo.");
                continue;
            }

            var availability = await catalogClient.CheckAvailabilityAsync(productId, quantity, cancellationToken);
            if (availability is null)
            {
                errors.Add($"Produto {productId} não encontrado no catálogo.");
                continue;
            }

            if (!availability.IsAvailable)
            {
                errors.Add($"Estoque insuficiente para '{product.Name}': solicitado {quantity}, disponível {availability.AvailableQuantity}.");
                continue;
            }

            // O preço vem sempre do catálogo, nunca do cliente.
            lines.Add(new OrderLine(product.Id, product.Name, product.Price, quantity));
        }

        if (errors.Count > 0)
        {
            logger.LogWarning("Pedido de {CustomerEmail} recusado: {Errors}", request.CustomerEmail, errors);
            throw new OrderRejectedException(errors);
        }

        var order = Order.Create(request.CustomerEmail, lines);

        repository.Add(order);

        // Publicado antes do SaveChanges de propósito: o outbox grava o evento na mesma transação
        // do pedido, e a entrega ao RabbitMQ só acontece depois do commit. Sem dual write.
        var orderCreated = new OrderCreated(
            EventId: Guid.NewGuid(),
            OrderId: order.Id,
            CustomerEmail: order.CustomerEmail,
            OrderDate: order.CreatedAt,
            TotalAmount: order.TotalAmount,
            CorrelationId: correlationContext.CorrelationId);
        await eventPublisher.PublishAsync(orderCreated, cancellationToken);

        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Pedido {OrderId} registrado para {CustomerEmail} com {ItemCount} item(ns), total {TotalAmount}. Evento {EventId} enfileirado",
            order.Id, order.CustomerEmail, order.Items.Count, order.TotalAmount, orderCreated.EventId);

        return OrderResponse.FromEntity(order);
    }

    public async Task<IReadOnlyList<OrderResponse>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var orders = await repository.ListAsync((page - 1) * pageSize, pageSize, cancellationToken);

        return orders.Select(OrderResponse.FromEntity).ToList();
    }

    public async Task<OrderResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await repository.GetByIdAsync(id, cancellationToken);

        return order is null ? null : OrderResponse.FromEntity(order);
    }

    public async Task<OrderResponse?> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await repository.GetByIdAsync(id, cancellationToken);
        if (order is null)
            return null;

        order.Cancel();
        await repository.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Pedido {OrderId} cancelado", order.Id);

        return OrderResponse.FromEntity(order);
    }
}
