using System.Net;
using System.Net.Http.Json;
using CatalogService.Application;
using Microsoft.AspNetCore.Mvc;

namespace CatalogService.Tests.Integration;

public sealed class ProductsApiTests(CatalogApiFactory factory) : IClassFixture<CatalogApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Post_CreatesProduct_AndGetReturnsIt()
    {
        var created = await CreateProductAsync("Teclado", 299.90m, 7);

        var response = await _client.GetAsync($"/api/products/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.NotNull(product);
        Assert.Equal("Teclado", product.Name);
        Assert.Equal(299.90m, product.Price);
        Assert.Equal(7, product.StockQuantity);
    }

    [Fact]
    public async Task Post_ReturnsCreatedWithLocationHeader()
    {
        var response = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest("Mouse", null, 89m, 3));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
    }

    [Fact]
    public async Task Post_WithInvalidPayload_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest("", null, 0m, -1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Contains("Name", problem.Errors.Keys);
        Assert.Contains("Price", problem.Errors.Keys);
        Assert.Contains("StockQuantity", problem.Errors.Keys);
    }

    [Fact]
    public async Task Get_UnknownProduct_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/products/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetList_ReturnsCreatedProducts()
    {
        var created = await CreateProductAsync("Produto listado", 10m, 1);

        var products = await _client.GetFromJsonAsync<List<ProductResponse>>("/api/products?pageSize=100");

        Assert.NotNull(products);
        Assert.Contains(products, p => p.Id == created.Id);
    }

    [Fact]
    public async Task Availability_ReportsSufficientAndInsufficientStock()
    {
        var created = await CreateProductAsync("Monitor", 1200m, 4);

        var enough = await _client.GetFromJsonAsync<StockAvailabilityResponse>(
            $"/api/products/{created.Id}/availability?quantity=4");
        var notEnough = await _client.GetFromJsonAsync<StockAvailabilityResponse>(
            $"/api/products/{created.Id}/availability?quantity=5");

        Assert.True(enough!.IsAvailable);
        Assert.False(notEnough!.IsAvailable);
        Assert.Equal(4, notEnough.AvailableQuantity);
    }

    [Fact]
    public async Task Availability_WithNonPositiveQuantity_ReturnsBadRequestProblem()
    {
        var created = await CreateProductAsync("Monitor", 1200m, 4);

        var response = await _client.GetAsync($"/api/products/{created.Id}/availability?quantity=0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Regra de negócio violada.", problem!.Title);
    }

    [Fact]
    public async Task PutStock_UpdatesQuantity()
    {
        var created = await CreateProductAsync("Cabo HDMI", 35m, 1);

        var response = await _client.PutAsJsonAsync($"/api/products/{created.Id}/stock", new UpdateStockRequest(50));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.Equal(50, product!.StockQuantity);
    }

    [Fact]
    public async Task Put_UpdatesProductDetails()
    {
        var created = await CreateProductAsync("Cabo", 35m, 1);

        var response = await _client.PutAsJsonAsync(
            $"/api/products/{created.Id}", new UpdateProductRequest("Cabo HDMI 2.1", "2 metros", 49.90m));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.Equal("Cabo HDMI 2.1", product!.Name);
        Assert.Equal(49.90m, product.Price);
    }

    [Fact]
    public async Task Delete_RemovesProduct()
    {
        var created = await CreateProductAsync("Descartável", 1m, 1);

        var deleteResponse = await _client.DeleteAsync($"/api/products/{created.Id}");
        var getResponse = await _client.GetAsync($"/api/products/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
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

    private async Task<ProductResponse> CreateProductAsync(string name, decimal price, int stock)
    {
        var response = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest(name, null, price, stock));
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<ProductResponse>())!;
    }
}
