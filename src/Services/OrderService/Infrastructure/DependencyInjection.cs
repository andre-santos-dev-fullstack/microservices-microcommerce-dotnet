using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderService.Application.Catalog;
using OrderService.Domain;
using OrderService.Infrastructure.Catalog;
using OrderService.Infrastructure.Data;
using OrderService.Infrastructure.Messaging;

namespace OrderService.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrderInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("OrderDb")
            ?? throw new InvalidOperationException("Connection string 'OrderDb' não configurada.");

        services.AddDbContext<OrderDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 5)));

        services.AddScoped<IOrderRepository, OrderRepository>();

        services.AddCatalogClient(configuration);
        services.AddOrderMessaging(configuration);

        services.AddHealthChecks()
            .AddDbContextCheck<OrderDbContext>("order-db", tags: [HealthTags.Ready])
            // Eventos represados aparecem como Degraded no /health geral, sem tirar o Order da readiness.
            .AddCheck<OutboxBacklogHealthCheck>("order-outbox", failureStatus: HealthStatus.Degraded);

        return services;
    }

    private static void AddCatalogClient(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration["Services:Catalog:BaseUrl"]
            ?? throw new InvalidOperationException("Configuração 'Services:Catalog:BaseUrl' não encontrada.");

        services.AddHttpClient<ICatalogClient, CatalogHttpClient>(client => client.BaseAddress = new Uri(baseUrl))
            // Retry com backoff exponencial, timeout por tentativa e total, e circuit breaker.
            .AddStandardResilienceHandler(options =>
            {
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(3);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
            });
    }

    /// <summary>
    /// Aplica as migrations pendentes na inicialização. Simplifica o ambiente local e o Docker Compose;
    /// em produção, o usual é aplicar migrations num passo separado do deploy.
    /// </summary>
    public static async Task ApplyMigrationsAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Database:ApplyMigrationsOnStartup", defaultValue: true))
            return;

        await using var scope = app.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        await context.Database.MigrateAsync();
    }
}
