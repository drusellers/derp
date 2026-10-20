namespace DERP.Abstractions;

/// <summary>Transport-independent outbound email. Addresses are single mailboxes, not lists.</summary>
public sealed record EmailMessage(string From, IReadOnlyList<string> To, string Subject, string TextBody, string? HtmlBody = null);

/// <summary>Sends immediately; completion is not proof of delivery. Do not call inside retryable database transactions.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}
