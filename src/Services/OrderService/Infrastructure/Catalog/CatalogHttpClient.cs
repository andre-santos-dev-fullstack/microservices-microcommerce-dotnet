using System.Net;
using System.Net.Http.Json;
using OrderService.Application.Catalog;
using Polly;

namespace OrderService.Infrastructure.Catalog;

/// <summary>
/// Client tipado do Catalog Service. Retry, timeout e circuit breaker são aplicados
/// pelo pipeline de resiliência registrado no <see cref="IHttpClientFactory"/>.
/// </summary>
internal sealed class CatalogHttpClient(HttpClient httpClient, ILogger<CatalogHttpClient> logger) : ICatalogClient
{
    public Task<CatalogProduct?> GetProductAsync(Guid productId, CancellationToken cancellationToken) =>
        GetOrNullAsync<CatalogProduct>($"api/products/{productId}", cancellationToken);

    public Task<CatalogAvailability?> CheckAvailabilityAsync(Guid productId, int quantity, CancellationToken cancellationToken) =>
        GetOrNullAsync<CatalogAvailability>($"api/products/{productId}/availability?quantity={quantity}", cancellationToken);

    private async Task<T?> GetOrNullAsync<T>(string uri, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var response = await httpClient.GetAsync(uri, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Catalog Service respondeu {StatusCode} para {Uri}", (int)response.StatusCode, uri);
                throw new CatalogUnavailableException($"O Catalog Service respondeu {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                ?? throw new CatalogUnavailableException("O Catalog Service retornou uma resposta vazia.");
        }
        catch (Exception ex) when (IsCommunicationFailure(ex, cancellationToken))
        {
            logger.LogWarning(ex, "Falha ao consultar o Catalog Service em {Uri}", uri);
            throw new CatalogUnavailableException("O Catalog Service está indisponível.", ex);
        }
    }

    // Falhas de rede, timeout e circuito aberto. Cancelamento pedido pelo chamador não entra aqui.
    private static bool IsCommunicationFailure(Exception ex, CancellationToken cancellationToken) => ex switch
    {
        HttpRequestException => true,
        ExecutionRejectedException => true,
        TaskCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false
    };
}
