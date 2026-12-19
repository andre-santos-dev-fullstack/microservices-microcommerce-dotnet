using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OrderService.Application.Catalog;
using OrderService.Infrastructure.Data;
using OrderService.Tests.Fakes;

namespace OrderService.Tests.Integration;

/// <summary>
/// Sobe a API real em memória com SQLite no lugar do PostgreSQL, um catálogo falso no lugar do
/// Catalog Service e o transporte em memória do MassTransit no lugar do RabbitMQ.
/// </summary>
/// <remarks>
/// O SQLite é um arquivo temporário (e não ":memory:") porque o outbox entrega mensagens em
/// background, com conexão e transação próprias, em paralelo às requisições.
/// </remarks>
public sealed class OrderApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"orderservice-tests-{Guid.NewGuid():N}.db");

    private string ConnectionString => $"Data Source={_databasePath}";

    public FakeCatalogClient Catalog { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
        builder.UseSetting("OpenTelemetry:OtlpEndpoint", string.Empty); // testes não exportam telemetria

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<OrderDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<OrderDbContext>>();
            services.AddDbContext<OrderDbContext>(options => options.UseSqlite(ConnectionString));

            services.RemoveAll<ICatalogClient>();
            services.AddSingleton<ICatalogClient>(Catalog);

            // Troca o RabbitMQ por um transporte em memória. O harness substitui a configuração do bus,
            // então o outbox é declarado de novo aqui, com o SQL de lock do SQLite.
            services.AddMassTransitTestHarness(bus =>
            {
                bus.AddEntityFrameworkOutbox<OrderDbContext>(outbox =>
                {
                    outbox.UseSqlite();
                    outbox.UseBusOutbox();
                    outbox.QueryDelay = TimeSpan.FromMilliseconds(100);
                });

                bus.AddConsumer<OrderCreatedProbe>();
            });
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Schema criado antes de o host subir: os serviços do outbox consultam o banco desde o início.
        // As migrations são específicas do PostgreSQL; no SQLite o schema vem do modelo.
        var options = new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(ConnectionString).Options;
        using (var context = new OrderDbContext(options))
            context.Database.EnsureCreated();

        return base.CreateHost(builder);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteDatabase();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            DeleteDatabase();
    }

    private void DeleteDatabase()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
            File.Delete(_databasePath);
    }
}
