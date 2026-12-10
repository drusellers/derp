using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class IAMPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.IamAuthentication), "iam.authentication.bootstrap", "Initialize local authentication",
            "One-time IAM bootstrap; browser host enforces actual local connection, antiforgery and rate limits. No public provisioning API.", ModuleOperationKind.Command, nameof(global::DERP.IAM.IamAuthentication.Bootstrap),
            [typeof(string), typeof(string), typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.IamAuthentication), "iam.authentication.state", "Authentication initialization state",
            "Initialization readiness, distinct from storage availability and liveness.", ModuleOperationKind.Query, nameof(global::DERP.IAM.IamAuthentication.State),
            [typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.IamAuthentication), "iam.authentication.login", "Verify local credentials",
            "Framework verification and fresh durable session; opaque references are credentials, never discovery data.", ModuleOperationKind.Command, nameof(global::DERP.IAM.IamAuthentication.Login),
            [typeof(string), typeof(string), typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.IamAuthentication), "iam.authentication.validate", "Validate session",
            "Recheck active user/identity and atomically enforce/touch idle and absolute expiry.", ModuleOperationKind.Command, nameof(global::DERP.IAM.IamAuthentication.Validate),
            [typeof(string), typeof(CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.IAM.IamAuthentication), "iam.authentication.revoke", "Revoke session",
            "Revoke the caller's durable session reference; no public administrative session API.", ModuleOperationKind.Command, nameof(global::DERP.IAM.IamAuthentication.Revoke),
            [typeof(string), typeof(CancellationToken)]),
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
