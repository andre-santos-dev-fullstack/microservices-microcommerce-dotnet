using System.Net;
using System.Net.Http.Json;

namespace ApiGateway.Tests;

public sealed class GatewayRoutingTests(GatewayFactory factory) : IClassFixture<GatewayFactory>
{
    private const string CorrelationHeader = "X-Correlation-Id";

    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/products")]
    [InlineData("/api/products/{id}")]
    [InlineData("/api/products/{id}/availability?quantity=2")]
    public async Task ProductRoutes_AreForwardedToCatalog_WithPathAndQueryPreserved(string template)
    {
        var path = template.Replace("{id}", Guid.NewGuid().ToString());

        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var forwarded = Assert.Single(factory.Forwarded, f => f.Uri.PathAndQuery == path);
        Assert.Equal("localhost:5001", forwarded.Uri.Authority);
    }

    [Fact]
    public async Task OrderRoutes_AreForwardedToOrder_WithMethodAndBody()
    {
        var path = $"/api/orders/{Guid.NewGuid()}/cancel";

        var response = await _client.PostAsJsonAsync(path, new { reason = "teste" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var forwarded = Assert.Single(factory.Forwarded, f => f.Uri.PathAndQuery == path);
        Assert.Equal("localhost:5002", forwarded.Uri.Authority);
        Assert.Equal(HttpMethod.Post, forwarded.Method);
        Assert.Contains("teste", forwarded.Body);
    }

    [Fact]
    public async Task ForwardedRequests_KeepTheGatewayHost_SoServicesBuildPublicUrls()
    {
        // Sem isso, o serviço montaria o header Location com o próprio endereço interno.
        var path = $"/api/orders/{Guid.NewGuid()}";

        await _client.GetAsync(path);

        var forwarded = Assert.Single(factory.Forwarded, f => f.Uri.PathAndQuery == path);
        Assert.Equal(_client.BaseAddress!.Authority, forwarded.Headers["Host"]);
    }

    [Theory]
    [InlineData("/api/unknown")]
    [InlineData("/api/notifications")]
    [InlineData("/products")]
    public async Task UnmappedPaths_ReturnNotFound_AndAreNotForwarded(string path)
    {
        var before = factory.Forwarded.Count;

        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, factory.Forwarded.Count);
    }

    [Fact]
    public async Task WithoutCorrelationId_GatewayGeneratesOne_AndReturnsIt()
    {
        var path = $"/api/products/{Guid.NewGuid()}";

        var response = await _client.GetAsync(path);

        var forwarded = Assert.Single(factory.Forwarded, f => f.Uri.PathAndQuery == path);
        Assert.True(Guid.TryParse(forwarded.Headers[CorrelationHeader], out _));
        Assert.Equal(forwarded.Headers[CorrelationHeader], Assert.Single(response.Headers.GetValues(CorrelationHeader)));
    }

    [Fact]
    public async Task WithCorrelationId_GatewayForwardsTheSameValue()
    {
        var path = $"/api/products/{Guid.NewGuid()}";
        var correlationId = Guid.NewGuid().ToString();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(CorrelationHeader, correlationId);

        var response = await _client.SendAsync(request);

        var forwarded = Assert.Single(factory.Forwarded, f => f.Uri.PathAndQuery == path);
        Assert.Equal(correlationId, forwarded.Headers[CorrelationHeader]);
        Assert.Equal(correlationId, Assert.Single(response.Headers.GetValues(CorrelationHeader)));
    }

    [Fact]
    public async Task WhenServiceReturnsCorrelationId_GatewayDoesNotDuplicateIt()
    {
        var correlationId = Guid.NewGuid().ToString();
        factory.DownstreamCorrelationId = correlationId;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{Guid.NewGuid()}");
            request.Headers.Add(CorrelationHeader, correlationId);

            var response = await _client.SendAsync(request);

            Assert.Equal(correlationId, Assert.Single(response.Headers.GetValues(CorrelationHeader)));
        }
        finally
        {
            factory.DownstreamCorrelationId = null;
        }
    }

    [Fact]
    public async Task WhenServiceIsUnavailable_ReturnsBadGateway()
    {
        factory.DownstreamUnavailable = true;
        try
        {
            var response = await _client.GetAsync("/api/products");

            Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        }
        finally
        {
            factory.DownstreamUnavailable = false;
        }
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/health")]
    public async Task HealthEndpoints_ReturnHealthy_WithoutForwarding(string path)
    {
        var before = factory.Forwarded.Count;

        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(before, factory.Forwarded.Count);
    }
}
