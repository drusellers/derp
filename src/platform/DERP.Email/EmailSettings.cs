using DERP.Abstractions.Modules;
using DERP.Email;

namespace DERP.ModuleDeclarations;

internal static class EmailSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new(EmailOptions.ProviderKey, "Delivery provider", "string (provider)",
            "Choose discard, local MIME files or TLS SMTP network submission.",
            ModuleSettingKind.Configuration, "Global / environment", new EmailOptions().Provider,
            "null (literal string), filesystem or smtp. SMTP failures never fall back.",
            "Settings → Email"),
        new(EmailOptions.DirectoryKey, "Output directory", "string (absolute path)",
            "Directory used by the filesystem provider; ignored by the null provider.",
            ModuleSettingKind.Configuration, "Global / environment", "Not set",
            "Required for filesystem; absolute, single-line path up to 4096 characters. Saving does not create the directory or prove delivery readiness.",
            "Settings → Email"),
        .. SmtpOptions.Fields.Select(field => new ModuleSettingDefinition(SmtpOptions.Key(field), "SMTP " + field,
            field == "Password" ? "string (credential)" : "string",
            field == "Password" ? "Write-only SMTP credential; current database storage is plaintext." : "SMTP connection/submission setting.",
            ModuleSettingKind.Configuration, "Global / environment", field == "Password" ? "Not set" : "See Email settings",
            "Required as applicable for SMTP; mandatory TLS, optional password authentication and a 1–120 second timeout. Saving does not send.",
            "Settings → Email") { Sensitive = field == "Password" })
    ];
}
