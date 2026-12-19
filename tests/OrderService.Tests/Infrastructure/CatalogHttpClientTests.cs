using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using OrderService.Application.Catalog;
using OrderService.Infrastructure.Catalog;

namespace OrderService.Tests.Infrastructure;

public sealed class CatalogHttpClientTests
{
    [Fact]
    public async Task GetProductAsync_ParsesCatalogResponse()
    {
        var id = Guid.NewGuid();
        // Mesmo formato que o Catalog Service devolve, incluindo campos que o Order ignora.
        var json = $$"""
            {"id":"{{id}}","name":"Teclado","description":"ABNT2","price":349.90,"stockQuantity":10,
             "createdAt":"2026-01-01T00:00:00Z","updatedAt":null}
            """;
        var client = CreateClient(_ => Json(HttpStatusCode.OK, json));

        var product = await client.GetProductAsync(id, CancellationToken.None);

        Assert.NotNull(product);
        Assert.Equal(id, product.Id);
        Assert.Equal("Teclado", product.Name);
        Assert.Equal(349.90m, product.Price);
    }

    [Fact]
    public async Task CheckAvailabilityAsync_SendsQuantityAndParsesResponse()
    {
        var id = Guid.NewGuid();
        HttpRequestMessage? sent = null;
        var client = CreateClient(request =>
        {
            sent = request;
            return Json(HttpStatusCode.OK,
                $$"""{"productId":"{{id}}","requestedQuantity":3,"availableQuantity":2,"isAvailable":false}""");
        });

        var availability = await client.CheckAvailabilityAsync(id, 3, CancellationToken.None);

        Assert.Equal($"/api/products/{id}/availability", sent!.RequestUri!.AbsolutePath);
        Assert.Equal("?quantity=3", sent.RequestUri.Query);
        Assert.NotNull(availability);
        Assert.False(availability.IsAvailable);
        Assert.Equal(2, availability.AvailableQuantity);
    }

    [Fact]
    public async Task GetProductAsync_ReturnsNullOnNotFound()
    {
        var client = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Null(await client.GetProductAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetProductAsync_ThrowsUnavailableOnServerError(HttpStatusCode status)
    {
        var client = CreateClient(_ => new HttpResponseMessage(status));

        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            client.GetProductAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task GetProductAsync_ThrowsUnavailableWhenConnectionFails()
    {
        var client = CreateClient(_ => throw new HttpRequestException("Connection refused"));

        var ex = await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            client.GetProductAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    private static CatalogHttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var httpClient = new HttpClient(new StubHandler(respond)) { BaseAddress = new Uri("http://catalog.test/") };
        return new CatalogHttpClient(httpClient, NullLogger<CatalogHttpClient>.Instance);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
