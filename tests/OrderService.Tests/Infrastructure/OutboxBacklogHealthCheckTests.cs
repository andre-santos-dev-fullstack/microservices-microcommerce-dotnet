using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderService.Infrastructure.Data;
using OrderService.Infrastructure.Messaging;

namespace OrderService.Tests.Infrastructure;

public sealed class OutboxBacklogHealthCheckTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly OrderDbContext _context;

    public OutboxBacklogHealthCheckTests()
    {
        _connection.Open();
        _context = new OrderDbContext(new DbContextOptionsBuilder<OrderDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task EmptyOutbox_IsHealthy()
    {
        var result = await CheckAsync();

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task RecentMessage_IsHealthy_BecauseDeliveryIsStillInProgress()
    {
        await AddOutboxMessageAsync(DateTime.UtcNow);

        var result = await CheckAsync();

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task MessagesPendingLongerThanLimit_AreReportedAsDegraded()
    {
        var old = DateTime.UtcNow - OutboxBacklogHealthCheck.MaxDeliveryDelay - TimeSpan.FromSeconds(5);
        await AddOutboxMessageAsync(old);
        await AddOutboxMessageAsync(old);
        await AddOutboxMessageAsync(DateTime.UtcNow);

        var result = await CheckAsync();

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.StartsWith("2 evento(s)", result.Description);
    }

    private Task<HealthCheckResult> CheckAsync()
    {
        var check = new OutboxBacklogHealthCheck(_context);
        var context = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("order-outbox", check, HealthStatus.Degraded, tags: null)
        };

        return check.CheckHealthAsync(context, CancellationToken.None);
    }

    private async Task AddOutboxMessageAsync(DateTime sentTime)
    {
        _context.Set<OutboxMessage>().Add(new OutboxMessage
        {
            MessageId = Guid.NewGuid(),
            SentTime = sentTime,
            ContentType = "application/json",
            MessageType = "urn:message:MicroCommerce.Contracts.Orders:OrderCreated",
            Body = "{}"
        });
        await _context.SaveChangesAsync();
    }
}
