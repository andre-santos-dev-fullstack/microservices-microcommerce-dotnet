namespace OrderService.Application;

/// <summary>
/// O pedido é válido no formato, mas não pode ser aceito (produto inexistente, estoque insuficiente).
/// A API traduz para HTTP 422, com a lista de problemas encontrados.
/// </summary>
public sealed class OrderRejectedException(IReadOnlyList<string> errors)
    : Exception("O pedido não pode ser registrado.")
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
