namespace OrderService.Application.Catalog;

/// <summary>
/// Porta de acesso ao Catalog Service. A aplicação depende desta abstração;
/// a implementação HTTP fica na infraestrutura.
/// </summary>
public interface ICatalogClient
{
    /// <summary>Retorna o produto ou <c>null</c> se ele não existir no catálogo.</summary>
    /// <exception cref="CatalogUnavailableException">Catalog fora do ar ou respondendo com erro.</exception>
    Task<CatalogProduct?> GetProductAsync(Guid productId, CancellationToken cancellationToken);

    /// <summary>Retorna a disponibilidade ou <c>null</c> se o produto não existir no catálogo.</summary>
    /// <exception cref="CatalogUnavailableException">Catalog fora do ar ou respondendo com erro.</exception>
    Task<CatalogAvailability?> CheckAvailabilityAsync(Guid productId, int quantity, CancellationToken cancellationToken);
}

/// <summary>Visão do Order sobre um produto: só os campos de que ele precisa.</summary>
public sealed record CatalogProduct(Guid Id, string Name, decimal Price);

public sealed record CatalogAvailability(Guid ProductId, int RequestedQuantity, int AvailableQuantity, bool IsAvailable);

/// <summary>O Catalog Service não respondeu de forma utilizável. A API traduz para HTTP 503.</summary>
public sealed class CatalogUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
