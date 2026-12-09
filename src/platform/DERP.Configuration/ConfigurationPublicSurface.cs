using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class ConfigurationPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Configuration.DerpConfigurationStore), "configuration.derp-configuration-store.set", "Set",
            "Set through DERP.Configuration.DerpConfigurationStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Configuration.DerpConfigurationStore.SetAsync),
            [typeof(global::DERP.Configuration.DerpConfigurationValue), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Configuration.DerpConfigurationStore), "configuration.derp-configuration-store.set-many", "Set Many",
            "Set Many through DERP.Configuration.DerpConfigurationStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Configuration.DerpConfigurationStore.SetManyAsync),
            [typeof(global::System.Collections.Generic.IReadOnlyList<global::DERP.Configuration.DerpConfigurationValue>), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Configuration.DerpConfigurationStore), "configuration.derp-configuration-store.delete", "Delete",
            "Delete through DERP.Configuration.DerpConfigurationStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Configuration.DerpConfigurationStore.DeleteAsync),
            [typeof(global::System.String), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [

    ]);
}
