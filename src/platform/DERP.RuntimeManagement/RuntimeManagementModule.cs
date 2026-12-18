using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class RuntimeManagementModule : IModule
{
    public ModuleDefinition Definition { get; } = new("runtime-management", "DERP.RuntimeManagement", "Runtime Management",
        "Process-lifetime role identity, PostgreSQL heartbeats and bounded operational inspection.", "platform")
    {
        Dependencies = ["DERP.Abstractions", "DERP.Data", "DERP.UserInterfaceManagement"],
        PublicSurfaceReviewed = true,
        CliRoots = ["runtime"],
        Operations = new[] { nameof(DERP.RuntimeManagement.RuntimeQueries.List), nameof(DERP.RuntimeManagement.RuntimeQueries.Describe), nameof(DERP.RuntimeManagement.RuntimeQueries.Roles),
            nameof(DERP.RuntimeManagement.RuntimeQueries.LatestRoleHeartbeat) }
            .Select(method => ModuleOperation.ForMethod(typeof(DERP.RuntimeManagement.RuntimeQueries),
                "runtime." + (method switch
                {
                    "Roles" => "roles.list",
                    "List" => "instances.list",
                    "LatestRoleHeartbeat" => "roles.heartbeat",
                    _ => "instances.describe"
                }),
                method, "Authorized runtime heartbeat inspection; not remote instance control.", ModuleOperationKind.Query, method,
                typeof(DERP.RuntimeManagement.RuntimeQueries).GetMethod(method)!.GetParameters().Select(p => p.ParameterType).ToArray(), ["runtime.instances.read"])).ToArray(),
        Permissions = [new("runtime.instances.read", "Inspect process identities, roles and heartbeat availability.")]
    };
}
