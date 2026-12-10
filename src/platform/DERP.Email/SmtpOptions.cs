using MimeKit;

namespace DERP.Email;

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Security { get; set; } = "starttls";
    public string Authentication { get; set; } = "none";
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 30;

    public static readonly string[] Fields = ["Host", "Port", "Security", "Authentication", "UserName", "Password", "From", "TimeoutSeconds"];
    public static string Key(string field) => "Email:Smtp:" + field;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host) || Host.Length > 253 || Host.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) || Host.Contains('/') || Host.Contains(':'))
            throw new InvalidOperationException("Email:Smtp:Host must be a DNS name or IPv4 address, without a scheme or port.");
        if (Port is < 1 or > 65535) throw new InvalidOperationException("Email:Smtp:Port must be between 1 and 65535.");
        if (Security is not ("starttls" or "tls")) throw new InvalidOperationException("Email:Smtp:Security must require starttls or tls.");
        if (Authentication is not ("none" or "password")) throw new InvalidOperationException("Email:Smtp:Authentication must be none or password.");
        if (Password is { Length: > 4096 } || Password?.Any(c => c is '\r' or '\n' or '\0') == true)
            throw new InvalidOperationException("Email:Smtp password must be at most 4096 characters without line breaks or NUL.");
        if (Authentication == "password" && (string.IsNullOrWhiteSpace(UserName) || UserName.Any(char.IsControl) || UserName.Length > 320 || string.IsNullOrEmpty(Password) || Password.Length > 4096 || Password.Any(c => c is '\r' or '\n' or '\0')))
            throw new InvalidOperationException("Email:Smtp password authentication requires a valid username and configured password.");
        if (!ValidMailbox(From)) throw new InvalidOperationException("Email:Smtp:From must be a single mailbox address.");
        if (TimeoutSeconds is < 1 or > 120) throw new InvalidOperationException("Email:Smtp:TimeoutSeconds must be between 1 and 120.");
    }

    public static bool ValidMailbox(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 320 && !value.Any(char.IsControl) && MailboxAddress.TryParse(value, out var mailbox) && mailbox.Address.IndexOf('@') > 0 && !mailbox.Address.EndsWith('@');
}
