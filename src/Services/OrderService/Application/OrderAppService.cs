using System.Diagnostics;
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
    OrderMetrics metrics,
    ILogger<OrderAppService> logger)
{
    public const int MaxPageSize = 100;

    public async Task<OrderResponse> CreateAsync(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        using var activity = OrderTelemetry.ActivitySource.StartActivity("order.create");

        // Itens repetidos do mesmo produto viram uma linha só, com as quantidades somadas.
        var requestedItems = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .ToList();
        activity?.SetTag("order.item_count", requestedItems.Count);

        ItemValidation validation;
        try
        {
            validation = await ValidateItemsAsync(requestedItems, cancellationToken);
        }
        catch (CatalogUnavailableException ex)
        {
            metrics.OrderRejected(OrderMetrics.RejectionReasons.CatalogUnavailable);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }

        if (validation.Errors.Count > 0)
        {
            foreach (var reason in validation.RejectionReasons)
                metrics.OrderRejected(reason);

            activity?.SetStatus(ActivityStatusCode.Error, "Pedido recusado.");
            logger.LogWarning("Pedido recusado: {Errors}", validation.Errors);
            throw new OrderRejectedException(validation.Errors);
        }

        var lines = validation.Lines;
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

        metrics.OrderCreated();
        activity?.SetTag("order.id", order.Id);

        logger.LogInformation(
            "Pedido {OrderId} registrado com {ItemCount} item(ns), total {TotalAmount}. Evento {EventId} enfileirado",
            order.Id, order.Items.Count, order.TotalAmount, orderCreated.EventId);

        return OrderResponse.FromEntity(order);
    }

    private sealed record ItemValidation(List<OrderLine> Lines, List<string> Errors, HashSet<string> RejectionReasons);

    /// <summary>Valida cada item no Catalog: existência, preço e estoque. Agrupa todos os problemas.</summary>
    private async Task<ItemValidation> ValidateItemsAsync(
        List<(Guid ProductId, int Quantity)> requestedItems, CancellationToken cancellationToken)
    {
        using var activity = OrderTelemetry.ActivitySource.StartActivity("catalog.validate-items");

        var validation = new ItemValidation([], [], []);

        foreach (var (productId, quantity) in requestedItems)
        {
            if (productId == Guid.Empty)
            {
                validation.Errors.Add("Item sem produto informado.");
                validation.RejectionReasons.Add(OrderMetrics.RejectionReasons.ProductNotFound);
                continue;
            }

            var product = await catalogClient.GetProductAsync(productId, cancellationToken);
            if (product is null)
            {
                validation.Errors.Add($"Produto {productId} não encontrado no catálogo.");
                validation.RejectionReasons.Add(OrderMetrics.RejectionReasons.ProductNotFound);
                continue;
            }

            var availability = await catalogClient.CheckAvailabilityAsync(productId, quantity, cancellationToken);
            if (availability is null)
            {
                validation.Errors.Add($"Produto {productId} não encontrado no catálogo.");
                validation.RejectionReasons.Add(OrderMetrics.RejectionReasons.ProductNotFound);
                continue;
            }

            if (!availability.IsAvailable)
            {
                validation.Errors.Add($"Estoque insuficiente para '{product.Name}': solicitado {quantity}, disponível {availability.AvailableQuantity}.");
                validation.RejectionReasons.Add(OrderMetrics.RejectionReasons.InsufficientStock);
                continue;
            }

            // O preço vem sempre do catálogo, nunca do cliente.
            validation.Lines.Add(new OrderLine(product.Id, product.Name, product.Price, quantity));
        }

        activity?.SetTag("catalog.items_checked", requestedItems.Count);
        activity?.SetTag("catalog.items_rejected", validation.Errors.Count);

        return validation;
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

        metrics.OrderCancelled();
        logger.LogInformation("Pedido {OrderId} cancelado", order.Id);

        return OrderResponse.FromEntity(order);
    }
}
