using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ModuleManagementModule : IModule
{
    public ModuleDefinition Definition { get; } = new("module-management", "DERP.ModuleManagement", "ModuleManagement",
        "Code-owned module registry, public capability discovery and validation.", "platform")
    {
        PublicSurfaceReviewed = true,
        Permissions = [new("modules.catalog.read", "Inspect module definitions; never grants execution.")],
        Operations =
        [
            new("modules.list", "List modules", "Inspect bounded module definitions.", ModuleOperationKind.Query,
                typeof(global::DERP.ModuleManagement.ModuleQuery), typeof(global::DERP.ModuleManagement.ModulePage), ["modules.catalog.read"]),
            new("modules.get", "Get module", "Inspect one owner-contributed definition.", ModuleOperationKind.Query,
                typeof(string), typeof(ModuleDefinition), ["modules.catalog.read"]),
            new("modules.surface", "Get module surface", "Inspect registered host adapters without executing them.", ModuleOperationKind.Query,
                typeof(string), typeof(ModuleSurfaceSnapshot), ["modules.catalog.read"]),
            new("modules.schemas", "Get operation schemas", "Inspect only registered request/result contracts; shape is not execution permission.", ModuleOperationKind.Query,
                typeof(global::DERP.ModuleManagement.ModuleOperationAddress), typeof(global::DERP.ModuleManagement.ModuleOperationSchemas), ["modules.catalog.read"])
        ],
        CliRoots = ["modules"],
        Dependencies = ["DERP.Abstractions"]
    };
}
