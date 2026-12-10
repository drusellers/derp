namespace DERP.Email;

/// <summary>Stored in DERP.Configuration, not host appsettings. Missing provider safely disables email.</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public const string ProviderKey = "Email:Provider";
    public const string DirectoryKey = "Email:Directory";
    public static bool ValidProvider(string? provider) => provider is "null" or "filesystem" or "smtp";
    public string Provider { get; set; } = "null";
    public string? Directory { get; set; }
    public SmtpOptions Smtp { get; set; } = new();

    public static bool ValidDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || directory.Length > 4096 || directory.Any(char.IsControl)
            || directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathFullyQualified(directory))
            return false;
        try { _ = Path.GetFullPath(directory); return true; }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    public void Validate()
    {
        if (!ValidProvider(Provider))
            throw new InvalidOperationException("Email:Provider must be null, filesystem or smtp.");
        if (Provider == "smtp") Smtp.Validate();
        if (Provider == "filesystem" && !ValidDirectory(Directory))
            throw new InvalidOperationException("Email:Directory must be an absolute, single-line filesystem directory.");
    }
}
