using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OrderService;

public static class HealthTags
{
    /// <summary>Checks sem os quais o serviço não consegue cumprir sua função.</summary>
    public const string Ready = "ready";
}

public static class HealthEndpoints
{
    /// <summary>
    /// <c>/health/live</c>: o processo responde (nenhuma dependência é consultada).<br/>
    /// <c>/health/ready</c>: as dependências essenciais (tag <see cref="HealthTags.Ready"/>) estão saudáveis; Degraded conta como não pronto.<br/>
    /// <c>/health</c>: visão geral com todos os checks; falhas não essenciais aparecem como Degraded.
    /// </summary>
    /// <remarks>
    /// Ficam fora das métricas HTTP: são chamados a cada poucos segundos e distorceriam taxa e latência.
    /// </remarks>
    public static void MapHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthTags.Ready),
            // Dependência essencial degradada = não pronto (o padrão do ASP.NET devolveria 200 para Degraded).
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
            }
        }).DisableHttpMetrics();
        app.MapHealthChecks("/health").DisableHttpMetrics();
    }
}
