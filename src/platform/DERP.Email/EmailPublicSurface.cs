using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class EmailPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Email.EmailSettingsOperations), "email.email-settings-operations.read", "Read",
            "Read through DERP.Email.EmailSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Email.EmailSettingsOperations.Read),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Email.EmailSettingsOperations), "email.email-settings-operations.save", "Save",
            "Save through DERP.Email.EmailSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Email.EmailSettingsOperations.Save),
            [typeof(global::System.String), typeof(global::DERP.Email.SaveEmailSettings), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Email.EmailSettingsOperations), "email.email-settings-operations.send-test", "Send test email",
            "Explicit SMTP test using saved configuration. Server acceptance is not inbox delivery.", ModuleOperationKind.Command,
            nameof(global::DERP.Email.EmailSettingsOperations.SendTest),
            [typeof(string), typeof(string), typeof(string), typeof(global::Microsoft.Extensions.Configuration.IConfiguration), typeof(CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("email.permissions.read-configuration", "Resource authorization operation ReadConfiguration; evaluated by the owning service.", "ReadConfiguration"),
        new("email.permissions.write-configuration", "Resource authorization operation WriteConfiguration; evaluated by the owning service.", "WriteConfiguration"),
    ]);
}
