namespace MicroCommerce.Contracts.Orders;

/// <summary>
/// Evento de integração publicado pelo Order Service quando um pedido é registrado.
/// </summary>
/// <remarks>
/// Contrato público entre serviços: evolua apenas adicionando campos opcionais.
/// Mudanças incompatíveis exigem um novo contrato (ou nova versão) publicado em paralelo.
/// </remarks>
/// <param name="EventId">Identificador único do evento; usado pelos consumidores para idempotência.</param>
/// <param name="OrderId">Pedido que originou o evento.</param>
/// <param name="CustomerEmail">E-mail do cliente para notificação.</param>
/// <param name="OrderDate">Data de criação do pedido (UTC).</param>
/// <param name="TotalAmount">Valor total do pedido.</param>
/// <param name="CorrelationId">Identificador que acompanha a requisição original entre os serviços.</param>
/// <param name="Version">Versão do contrato.</param>
public sealed record OrderCreated(
    Guid EventId,
    Guid OrderId,
    string CustomerEmail,
    DateTime OrderDate,
    decimal TotalAmount,
    Guid CorrelationId,
    int Version = OrderCreated.CurrentVersion)
{
    public const int CurrentVersion = 1;
}
