namespace NotificationService.Email;

public sealed record EmailMessage(string To, string Subject, string Body);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Simula o envio: não há servidor SMTP; o "envio" é registrado no log estruturado.</summary>
internal sealed class SimulatedEmailSender(ILogger<SimulatedEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("E-mail simulado enviado para {Recipient}: {Subject}", message.To, message.Subject);

        return Task.CompletedTask;
    }
}
