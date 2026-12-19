using System.Collections.Concurrent;
using NotificationService.Email;

namespace NotificationService.Tests.Fakes;

/// <summary>Registra os e-mails "enviados" e pode simular falhas do provedor de e-mail.</summary>
public sealed class RecordingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();
    private int _attempts;

    /// <summary>Quantas chamadas iniciais devem falhar antes de o envio funcionar.</summary>
    public int FailuresBeforeSuccess { get; set; }

    public int Attempts => _attempts;

    public IReadOnlyList<EmailMessage> Sent => _sent.ToList();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var attempt = Interlocked.Increment(ref _attempts);
        if (attempt <= FailuresBeforeSuccess)
            throw new InvalidOperationException($"Falha simulada no envio (tentativa {attempt}).");

        _sent.Enqueue(message);
        return Task.CompletedTask;
    }
}
