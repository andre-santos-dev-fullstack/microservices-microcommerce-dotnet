using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Yarp.ReverseProxy.Forwarder;

namespace ApiGateway.Tests;

/// <summary>Requisição que o gateway encaminhou a um serviço interno.</summary>
public sealed record ForwardedRequest(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string Body);

/// <summary>
/// Sobe o gateway real (rotas, CORS e transforms da configuração), trocando a camada HTTP do YARP
/// por um handler falso: nenhum serviço interno precisa estar rodando.
/// </summary>
public sealed class GatewayFactory : WebApplicationFactory<Program>
{
    private readonly ConcurrentQueue<ForwardedRequest> _forwarded = new();

    public IReadOnlyList<ForwardedRequest> Forwarded => _forwarded.ToList();

    /// <summary>Quando verdadeiro, simula o serviço interno fora do ar.</summary>
    public bool DownstreamUnavailable { get; set; }

    /// <summary>Quando preenchido, o serviço interno devolve este X-Correlation-Id na resposta.</summary>
    public string? DownstreamCorrelationId { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("OpenTelemetry:OtlpEndpoint", string.Empty); // testes não exportam telemetria

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IForwarderHttpClientFactory>();
            services.AddSingleton<IForwarderHttpClientFactory>(new FakeForwarderHttpClientFactory(this));
        });
    }

    private sealed class FakeForwarderHttpClientFactory(GatewayFactory factory) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
            new(new RecordingHandler(factory), disposeHandler: true);
    }

    private sealed class RecordingHandler(GatewayFactory factory) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (factory.DownstreamUnavailable)
                throw new HttpRequestException("Connection refused (simulado)");

            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            factory._forwarded.Enqueue(new ForwardedRequest(request.Method, request.RequestUri!, headers, body));

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true}""", Encoding.UTF8, "application/json")
            };
            if (factory.DownstreamCorrelationId is not null)
                response.Headers.Add("X-Correlation-Id", factory.DownstreamCorrelationId);

            return response;
        }
    }
}
