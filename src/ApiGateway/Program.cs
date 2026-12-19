using ApiGateway;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability();

// CORS centralizado: só o gateway é exposto ao navegador; os serviços internos não precisam de política própria.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(CorrelationIdTransforms.HeaderName, "Location")));

// Rotas e destinos vêm da seção "ReverseProxy" da configuração (sobrescrita por variáveis de ambiente no Docker).
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddTransforms(CorrelationIdTransforms.Apply);

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseCors();

// Mesmo contrato dos serviços. O gateway não tem dependências próprias: live e ready respondem igual.
// Fora das métricas HTTP: são chamados a cada poucos segundos e distorceriam taxa e latência.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
app.MapHealthChecks("/health").DisableHttpMetrics();
app.MapReverseProxy();

app.Run();

// Exposto para os testes de integração (WebApplicationFactory<Program>).
public partial class Program;
