using DERP.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;

namespace DERP.Email;

/// <summary>Intentionally discards email without filesystem or network access.</summary>
public sealed class NullEmailSender : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        return Task.CompletedTask;
    }
}

/// <summary>Writes MIME .eml files for inspection, never network delivery.</summary>
public sealed class FileSystemEmailSender : IEmailSender
{
    private readonly string directory;
    private readonly TimeProvider clock;

    public FileSystemEmailSender(string directory, TimeProvider clock)
    {
        if (!EmailOptions.ValidDirectory(directory)) throw new ArgumentException("An absolute email directory is required.", nameof(directory));
        this.directory = Path.GetFullPath(directory);
        this.clock = clock;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(message);
        using var mime = EmailMime.Create(message, clock);

        System.IO.Directory.CreateDirectory(directory);
        // Publish only complete messages; names never include user-controlled headers or addresses.
        var name = Guid.NewGuid().ToString("N");
        var temporary = Path.Combine(directory, name + ".tmp");
        var destination = Path.Combine(directory, name + ".eml");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
                await mime.WriteToAsync(new FormatOptions { NewLineFormat = NewLineFormat.Dos }, stream, ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal static class EmailMime
{
    public static MimeMessage Create(EmailMessage message, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(message);
        var mime = new MimeMessage();
        try
        {
            mime.From.Add(Mailbox(message.From));
            if (message.To is null || message.To.Count == 0) throw new ArgumentException("At least one recipient is required.");
            foreach (var address in message.To) mime.To.Add(Mailbox(address));
            if (message.Subject is null || message.Subject.Any(c => c is '\r' or '\n' or '\0'))
                throw new ArgumentException("Subject must be a single line.");
            ArgumentNullException.ThrowIfNull(message.TextBody);
            mime.Subject = message.Subject;
            mime.Date = clock.GetUtcNow();
            mime.MessageId = MimeUtils.GenerateMessageId();
            mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();
            return mime;
        }
        catch { mime.Dispose(); throw; }
    }

    private static MailboxAddress Mailbox(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Any(char.IsControl) || !MailboxAddress.TryParse(address, out var mailbox))
            throw new ArgumentException("A valid single mailbox address is required.");
        return mailbox;
    }
}

/// <summary>Captures one current options value per send, including provider switches after configuration reload.</summary>
internal sealed class ConfiguredEmailSender(IOptionsMonitor<EmailOptions> options, TimeProvider clock) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var current = options.CurrentValue;
        current.Validate(); // Unknown or unavailable adapters must never fall back to silent discard.
        IEmailSender sender = current.Provider switch
        {
            "null" => new NullEmailSender(),
            "filesystem" => new FileSystemEmailSender(current.Directory!, clock),
            "smtp" => new SmtpEmailSender(current.Smtp, clock),
            _ => throw new InvalidOperationException("Unsupported email provider.")
        };
        return sender.SendAsync(message, ct);
    }
}

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddDerpEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.TryAddSingleton<IEmailSender, ConfiguredEmailSender>();
        return services;
    }
}
