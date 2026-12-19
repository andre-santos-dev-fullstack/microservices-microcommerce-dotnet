using CatalogService.Domain;
using CatalogService.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CatalogService.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CatalogDb")
            ?? throw new InvalidOperationException("Connection string 'CatalogDb' não configurada.");

        services.AddDbContext<CatalogDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 5)));

        services.AddScoped<IProductRepository, ProductRepository>();

        services.AddHealthChecks().AddDbContextCheck<CatalogDbContext>("catalog-db", tags: [HealthTags.Ready]);

        return services;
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
        var context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await context.Database.MigrateAsync();
    }
}
