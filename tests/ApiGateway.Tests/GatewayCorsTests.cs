using System.Net;

namespace ApiGateway.Tests;

public sealed class GatewayCorsTests(GatewayFactory factory) : IClassFixture<GatewayFactory>
{
    private const string AllowedOrigin = "http://localhost:5173";

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Preflight_FromAllowedOrigin_IsAnsweredByGateway()
    {
        using var request = Preflight(AllowedOrigin);
        var before = factory.Forwarded.Count;

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("POST", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Methods")));
        Assert.Equal(before, factory.Forwarded.Count); // o preflight não chega aos serviços
    }

    [Fact]
    public async Task Preflight_FromUnknownOrigin_GetsNoCorsHeaders()
    {
        using var request = Preflight("https://site-desconhecido.example");

        var response = await _client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task SimpleRequest_FromAllowedOrigin_ExposesCorrelationAndLocationHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/products");
        request.Headers.Add("Origin", AllowedOrigin);

        var response = await _client.SendAsync(request);

        Assert.Equal(AllowedOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        var exposed = Assert.Single(response.Headers.GetValues("Access-Control-Expose-Headers"));
        Assert.Contains("X-Correlation-Id", exposed);
        Assert.Contains("Location", exposed);
    }

    private static HttpRequestMessage Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/orders");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        return request;
    }
}
