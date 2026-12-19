using CatalogService.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace CatalogService.Tests.Integration;

/// <summary>
/// Sobe a API real em memória, trocando o PostgreSQL por SQLite em memória.
/// Exercita rotas, validação, ProblemDetails e EF Core sem depender de Docker.
/// </summary>
public sealed class CatalogApiFactory : WebApplicationFactory<Program>
{
    // O banco SQLite em memória vive enquanto a conexão estiver aberta.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
        builder.UseSetting("OpenTelemetry:OtlpEndpoint", string.Empty); // testes não exportam telemetria

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<CatalogDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<CatalogDbContext>>();

            services.AddDbContext<CatalogDbContext>(options => options.UseSqlite(_connection));
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        _connection.Open();

        var host = base.CreateHost(builder);

        // As migrations são específicas do PostgreSQL; no SQLite o schema é criado a partir do modelo.
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.EnsureCreated();

        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }
}
