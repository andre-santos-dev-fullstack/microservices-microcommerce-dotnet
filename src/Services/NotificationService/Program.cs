using MicroCommerce.Observability;
using NotificationService;
using NotificationService.Email;
using NotificationService.Messaging;
using NotificationService.Notifications;

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability("notification-service", observability =>
{
    observability.InstrumentMassTransit = true; // consumo, retry e falhas por fila
    observability.ActivitySources.Add(NotificationTelemetry.ActivitySourceName);
    observability.Meters.Add(NotificationMetrics.MeterName);
});
builder.Services.AddSingleton<NotificationMetrics>();

builder.Services.AddHealthChecks();
builder.Services.AddSingleton<INotificationStore, InMemoryNotificationStore>();
builder.Services.AddSingleton<IEmailSender, SimulatedEmailSender>();
builder.Services.AddNotificationMessaging(builder.Configuration);

var app = builder.Build();

app.MapHealthEndpoints();

// Consulta das notificações processadas por esta instância (para demonstração).
app.MapGet("/api/notifications", (INotificationStore store, int count = 20) =>
    Results.Ok(store.GetRecent(Math.Clamp(count, 1, 100))));

app.Run();

// Exposto para os testes de integração (WebApplicationFactory<Program>).
public partial class Program;
