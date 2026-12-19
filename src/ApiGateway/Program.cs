using ApiGateway;

var builder = WebApplication.CreateBuilder(args);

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

app.MapHealthChecks("/health");
app.MapReverseProxy();

app.Run();

// Exposto para os testes de integração (WebApplicationFactory<Program>).
public partial class Program;
