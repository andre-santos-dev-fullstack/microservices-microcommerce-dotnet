using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MassTransit.Testing;
using MicroCommerce.Contracts.Orders;
using Microsoft.AspNetCore.Mvc;
using OrderService.Application;

namespace OrderService.Tests.Integration;

public sealed class OrdersApiTests(OrderApiFactory factory) : IClassFixture<OrderApiFactory>
{
    private const string Email = "cliente@exemplo.com";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Post_WithAvailableProducts_CreatesOrder()
    {
        var keyboard = factory.Catalog.AddProduct("Teclado", 300m, stock: 5);

        var response = await _client.PostAsJsonAsync("/api/orders",
            new CreateOrderRequest(Email, [new(keyboard.Id, 2)]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        var order = await response.Content.ReadFromJsonAsync<OrderResponse>();
        Assert.Equal("Created", order!.Status);
        Assert.Equal(600m, order.TotalAmount);
        Assert.Equal("Teclado", Assert.Single(order.Items).ProductName);
    }

    [Fact]
    public async Task Post_PublishesOrderCreatedThroughOutbox_WithCorrelationIdFromHeader()
    {
        var keyboard = factory.Catalog.AddProduct("Teclado", 300m, stock: 5);
        var correlationId = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = JsonContent.Create(new CreateOrderRequest(Email, [new(keyboard.Id, 1)]))
        };
        request.Headers.Add("X-Correlation-Id", correlationId.ToString());

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(correlationId.ToString(), Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        var order = (await response.Content.ReadFromJsonAsync<OrderResponse>())!;

        // O evento sai do outbox (gravado com o pedido) e chega ao bus pelo serviço de entrega, em background.
        var published = await WaitForPublishedAsync(order.Id);

        Assert.Equal(correlationId, published.CorrelationId);
        Assert.Equal(300m, published.TotalAmount);
        Assert.Equal(Email, published.CustomerEmail);
    }

    [Fact]
    public async Task Post_WithUnknownProduct_ReturnsUnprocessableEntityWithErrors()
    {
        var response = await _client.PostAsJsonAsync("/api/orders",
            new CreateOrderRequest(Email, [new(Guid.NewGuid(), 1)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = await ReadErrorsAsync(response);
        Assert.Contains(errors, e => e.Contains("não encontrado"));
    }

    [Fact]
    public async Task Post_WithInsufficientStock_ReturnsUnprocessableEntityWithErrors()
    {
        var keyboard = factory.Catalog.AddProduct("Teclado", 300m, stock: 1);

        var response = await _client.PostAsJsonAsync("/api/orders",
            new CreateOrderRequest(Email, [new(keyboard.Id, 3)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var errors = await ReadErrorsAsync(response);
        Assert.Contains(errors, e => e.Contains("Estoque insuficiente"));
    }

    [Fact]
    public async Task Post_WithInvalidPayload_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest("invalido", []));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("CustomerEmail", problem!.Errors.Keys);
        Assert.Contains("Items", problem.Errors.Keys);
    }

    [Fact]
    public async Task Post_WhenCatalogIsUnavailable_ReturnsServiceUnavailable()
    {
        var keyboard = factory.Catalog.AddProduct("Teclado", 300m, stock: 5);
        factory.Catalog.IsUnavailable = true;
        try
        {
            var response = await _client.PostAsJsonAsync("/api/orders",
                new CreateOrderRequest(Email, [new(keyboard.Id, 1)]));

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }
        finally
        {
            factory.Catalog.IsUnavailable = false;
        }
    }

    [Fact]
    public async Task GetById_ReturnsCreatedOrder_AndList_ContainsIt()
    {
        var created = await CreateOrderAsync();

        var order = await _client.GetFromJsonAsync<OrderResponse>($"/api/orders/{created.Id}");
        var list = await _client.GetFromJsonAsync<List<OrderResponse>>("/api/orders?pageSize=100");

        Assert.Equal(created.Id, order!.Id);
        Assert.Single(order.Items);
        Assert.Contains(list!, o => o.Id == created.Id);
    }

    [Fact]
    public async Task GetById_UnknownOrder_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/orders/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_CancelsOrder_AndSecondCancelReturnsBadRequest()
    {
        var created = await CreateOrderAsync();

        var first = await _client.PostAsync($"/api/orders/{created.Id}/cancel", null);
        var second = await _client.PostAsync($"/api/orders/{created.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("Cancelled", (await first.Content.ReadFromJsonAsync<OrderResponse>())!.Status);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/health")]
    public async Task HealthEndpoints_ReturnHealthy(string path)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    private async Task<OrderResponse> CreateOrderAsync()
    {
        var product = factory.Catalog.AddProduct("Produto", 10m, stock: 10);
        var response = await _client.PostAsJsonAsync("/api/orders", new CreateOrderRequest(Email, [new(product.Id, 1)]));
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<OrderResponse>())!;
    }

    /// <summary>Aguarda o evento chegar a um assinante (o outbox entrega em background).</summary>
    private async Task<OrderCreated> WaitForPublishedAsync(Guid orderId)
    {
        var harness = factory.Services.GetTestHarness();
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            var message = harness.Consumed
                .Select<OrderCreated>(m => m.Context.Message.OrderId == orderId)
                .Select(m => m.Context.Message)
                .FirstOrDefault();

            if (message is not null)
                return message;

            await Task.Delay(100);
        }

        throw new TimeoutException($"OrderCreated do pedido {orderId} não foi publicado em 10 s.");
    }

    private static async Task<List<string>> ReadErrorsAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return json.RootElement.GetProperty("errors").EnumerateArray().Select(e => e.GetString()!).ToList();
    }
}
