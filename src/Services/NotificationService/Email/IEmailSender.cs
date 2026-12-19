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
        logger.LogInformation("E-mail simulado enviado para {Recipient}: {Subject}", MaskEmail(message.To), message.Subject);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Os logs são centralizados (Loki): o endereço completo do cliente não precisa ir para lá.
    /// "ana@exemplo.com" vira "a***@exemplo.com".
    /// </summary>
    internal static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }
}
