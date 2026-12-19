using System.Diagnostics;
using OrderService.Application;

namespace OrderService.Api;

/// <summary>
/// Lê o header <c>X-Correlation-Id</c> (ou gera um novo), devolve-o na resposta
/// e o inclui no escopo de log de toda a requisição.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context, CorrelationContext correlationContext)
    {
        var correlationId = Guid.TryParse(context.Request.Headers[HeaderName], out var received)
            ? received
            : Guid.NewGuid();

        correlationContext.CorrelationId = correlationId;
        context.Response.Headers[HeaderName] = correlationId.ToString();

        // Liga o CorrelationId ao trace: no Tempo, ele vira um atributo pesquisável do span da requisição.
        Activity.Current?.SetTag("correlation.id", correlationId.ToString());

        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            await next(context);
        }
    }
}

/// <summary>Implementação com escopo da requisição, preenchida pelo <see cref="CorrelationIdMiddleware"/>.</summary>
internal sealed class CorrelationContext : ICorrelationContext
{
    public Guid CorrelationId { get; set; } = Guid.NewGuid();
}
