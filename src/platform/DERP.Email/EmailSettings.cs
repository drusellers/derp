using DERP.Abstractions.Modules;
using DERP.Email;

namespace DERP.ModuleDeclarations;

internal static class EmailSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new(EmailOptions.ProviderKey, "Delivery provider", "string (provider)",
            "Choose whether email is discarded or saved to local files.",
            ModuleSettingKind.Configuration, "Global / environment", new EmailOptions().Provider,
            "null (literal string) or filesystem. SMTP is not implemented.",
            "Settings → Email"),
        new(EmailOptions.DirectoryKey, "Output directory", "string (absolute path)",
            "Directory used by the filesystem provider; ignored by the null provider.",
            ModuleSettingKind.Configuration, "Global / environment", "Not set",
            "Required for filesystem; absolute, single-line path up to 4096 characters. Saving does not create the directory or prove delivery readiness.",
            "Settings → Email")
    ];
}
