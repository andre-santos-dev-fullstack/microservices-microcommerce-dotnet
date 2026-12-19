using CatalogService;
using CatalogService.Api;
using CatalogService.Application;
using CatalogService.Infrastructure;
using MicroCommerce.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability("catalog-service", observability =>
{
    observability.InstrumentNpgsql = true;
    observability.Meters.Add(CatalogMetrics.MeterName);
});
builder.Services.AddSingleton<CatalogMetrics>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

builder.Services.AddScoped<ProductService>();
builder.Services.AddCatalogInfrastructure(builder.Configuration);

var app = builder.Build();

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
