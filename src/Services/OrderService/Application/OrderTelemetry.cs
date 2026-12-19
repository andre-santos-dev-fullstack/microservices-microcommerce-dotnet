using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace OrderService.Application;

/// <summary>
/// Spans próprios do Order: só as operações de negócio que as instrumentações automáticas
/// (ASP.NET Core, HttpClient, Npgsql, MassTransit) não enxergam como uma unidade.
/// </summary>
public static class OrderTelemetry
{
    public const string ActivitySourceName = "MicroCommerce.Orders";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);
}

/// <summary>
/// Métricas de negócio do Order. Labels só com valores de um conjunto fixo e pequeno:
/// nunca IDs de pedido, produto ou cliente.
/// </summary>
public sealed class OrderMetrics
{
    public const string MeterName = "MicroCommerce.Orders";

    /// <summary>Valores possíveis do label <c>reason</c> de pedidos recusados.</summary>
    public static class RejectionReasons
    {
        public const string ProductNotFound = "product_not_found";
        public const string InsufficientStock = "insufficient_stock";
        public const string CatalogUnavailable = "catalog_unavailable";
    }

    private readonly Counter<long> _created;
    private readonly Counter<long> _cancelled;
    private readonly Counter<long> _rejected;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _created = meter.CreateCounter<long>("microcommerce.orders.created", unit: "{order}",
            description: "Pedidos registrados.");
        _cancelled = meter.CreateCounter<long>("microcommerce.orders.cancelled", unit: "{order}",
            description: "Pedidos cancelados.");
        _rejected = meter.CreateCounter<long>("microcommerce.orders.rejected", unit: "{order}",
            description: "Pedidos recusados, por motivo.");
    }

    public void OrderCreated() => _created.Add(1);

    public void OrderCancelled() => _cancelled.Add(1);

    public void OrderRejected(string reason) => _rejected.Add(1, new KeyValuePair<string, object?>("reason", reason));
}
