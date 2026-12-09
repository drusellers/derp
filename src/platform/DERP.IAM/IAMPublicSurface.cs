using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class IAMPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.LocalIdentityStore), "iam.local-identity-store.create-user", "Create User",
            "Create User through DERP.IAM.LocalIdentityStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.IAM.LocalIdentityStore.CreateUserAsync),
            [typeof(global::DERP.IAM.CreateLocalUserRequest), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.LocalIdentityStore), "iam.local-identity-store.find-identity", "Find Identity",
            "Find Identity through DERP.IAM.LocalIdentityStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.IAM.LocalIdentityStore.FindIdentityAsync),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [

    ]);
}
