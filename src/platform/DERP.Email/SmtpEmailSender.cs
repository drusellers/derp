using DERP.Abstractions;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace DERP.Email;

/// <summary>Immediate TLS SMTP submission. No retries: an interrupted reply may hide server acceptance.</summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly SmtpOptions options;
    private readonly TimeProvider clock;
    private readonly Func<SmtpClient> createClient;
    public SmtpEmailSender(SmtpOptions options, TimeProvider clock) : this(options, clock, () => new SmtpClient()) { }
    internal SmtpEmailSender(SmtpOptions options, TimeProvider clock, Func<SmtpClient> createClient)
    { this.options = options; this.clock = clock; this.createClient = createClient; }
    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        options.Validate();
        using var mime = EmailMime.Create(message, clock);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        using var client = createClient();
        client.Timeout = options.TimeoutSeconds * 1000;
        try
        {
            // Never Auto/StartTlsWhenAvailable, custom certificate callbacks or protocol logging.
            await client.ConnectAsync(options.Host, options.Port,
                options.Security == "tls" ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, deadline.Token);
            if (options.Authentication == "password")
                await client.AuthenticateAsync(options.UserName, options.Password, deadline.Token);
            await client.SendAsync(mime, deadline.Token);
            // Submission succeeded. A failed QUIT must not misreport accepted mail as failed and encourage duplicates.
            try { await client.DisconnectAsync(true, deadline.Token); }
            catch (Exception ex) when (ex is IOException or MailKit.ProtocolException or MailKit.CommandException
                or System.Net.Sockets.SocketException or OperationCanceledException) { }
        }
        catch (Exception ex) when (ct.IsCancellationRequested && ex is OperationCanceledException or SslHandshakeException)
        { throw new OperationCanceledException(ct); }
        catch (Exception ex) when (ex is SslHandshakeException or IOException or MailKit.ProtocolException or MailKit.CommandException
            or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException
            or MailKit.Security.AuthenticationException or OperationCanceledException or NotSupportedException or InvalidOperationException or TimeoutException)
        {
            // Do not expose server replies, endpoint credentials or message content to UI/logs.
            throw new EmailDeliveryException();
        }
    }
}

public sealed class EmailDeliveryException() : Exception(
    "SMTP submission failed or timed out. Check TLS, credentials and server access. Acceptance may be unknown; verify before retrying.");
