using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderService.Application;
using OrderService.Application.Catalog;
using OrderService.Domain;

namespace OrderService.Api;

/// <summary>
/// Traduz exceções conhecidas em ProblemDetails:
/// regra violada → 400, pedido recusado → 422, Catalog indisponível → 503.
/// As demais seguem para o tratamento padrão (500).
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            DomainException => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Regra de negócio violada.",
                Detail = exception.Message
            },
            OrderRejectedException rejected => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Pedido recusado.",
                Detail = rejected.Message,
                Extensions = { ["errors"] = rejected.Errors }
            },
            CatalogUnavailableException => new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Catálogo indisponível.",
                Detail = "Não foi possível validar os produtos no momento. Tente novamente em instantes."
            },
            _ => null
        };

        if (problem is null)
            return false;

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }
}
