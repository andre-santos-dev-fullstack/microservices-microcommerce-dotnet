using MicroCommerce.Observability;
using OrderService;
using OrderService.Api;
using OrderService.Application;
using OrderService.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability("order-service", observability =>
{
    observability.InstrumentOutgoingHttp = true; // chamadas ao Catalog
    observability.InstrumentNpgsql = true;
    observability.InstrumentMassTransit = true;  // publicação pelo outbox
    observability.ActivitySources.Add(OrderTelemetry.ActivitySourceName);
    observability.Meters.Add(OrderMetrics.MeterName);
    observability.Meters.Add("Polly"); // tentativas, timeouts e circuit breaker da chamada ao Catalog
});
builder.Services.AddSingleton<OrderMetrics>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddScoped<CorrelationContext>();
builder.Services.AddScoped<ICorrelationContext>(sp => sp.GetRequiredService<CorrelationContext>());
builder.Services.AddScoped<OrderAppService>();
builder.Services.AddOrderInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

// Em Development sempre; em outros ambientes (ex.: Docker Compose) só se Swagger:Enabled=true.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHealthEndpoints();

await app.ApplyMigrationsAsync();

app.Run();

// Exposto para os testes de integração (WebApplicationFactory<Program>).
public partial class Program;
