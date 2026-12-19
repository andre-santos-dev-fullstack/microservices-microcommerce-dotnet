using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace ApiGateway;

/// <summary>
/// Garante um <c>X-Correlation-Id</c> em toda requisição encaminhada: repassa o do cliente
/// ou gera um novo, e o devolve na resposta. Os serviços usam o valor nos logs e nos eventos.
/// </summary>
internal static class CorrelationIdTransforms
{
    public const string HeaderName = "X-Correlation-Id";

    public static void Apply(TransformBuilderContext context)
    {
        context.AddRequestTransform(transform =>
        {
            var incoming = transform.HttpContext.Request.Headers[HeaderName].ToString();
            var correlationId = string.IsNullOrWhiteSpace(incoming) ? Guid.NewGuid().ToString() : incoming;

            // O header original do cliente já é copiado pelo YARP; só falta incluí-lo quando não veio.
            if (string.IsNullOrWhiteSpace(incoming))
                transform.ProxyRequest.Headers.TryAddWithoutValidation(HeaderName, correlationId);

            transform.HttpContext.Items[HeaderName] = correlationId;

            // Liga o CorrelationId ao trace: no Tempo, ele vira um atributo pesquisável do span.
            System.Diagnostics.Activity.Current?.SetTag("correlation.id", correlationId);

            return ValueTask.CompletedTask;
        });

        context.AddResponseTransform(transform =>
        {
            var response = transform.HttpContext.Response;
            if (!response.Headers.ContainsKey(HeaderName)
                && transform.HttpContext.Items[HeaderName] is string correlationId)
            {
                response.Headers[HeaderName] = correlationId;
            }

            return ValueTask.CompletedTask;
        });
    }
}
