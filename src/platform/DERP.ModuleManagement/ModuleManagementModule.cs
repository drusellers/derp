using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class ModuleManagementModule : IModule
{
    public const string CapabilityReferenceOperationId = "modules.capabilities";

    public ModuleDefinition Definition { get; } = new("module-management", "DERP.ModuleManagement", "ModuleManagement",
        "Code-owned module registry, public capability discovery and validation.", "platform")
    {
        PublicSurfaceReviewed = true,
        Permissions = [new("modules.catalog.read", "Inspect module definitions; never grants execution.")],
        Operations =
        [
            new("modules.list", "List modules", "Inspect bounded module definitions.", ModuleOperationKind.Query,
                typeof(global::DERP.ModuleManagement.ModuleQuery), typeof(global::DERP.ModuleManagement.ModulePage), ["modules.catalog.read"]) { IsInfrastructure = true },
            new("modules.get", "Get module", "Inspect one owner-contributed definition.", ModuleOperationKind.Query,
                typeof(string), typeof(ModuleDefinition), ["modules.catalog.read"]) { IsInfrastructure = true },
            new("modules.surface", "Get module surface", "Inspect registered host adapters without executing them.", ModuleOperationKind.Query,
                typeof(string), typeof(ModuleSurfaceSnapshot), ["modules.catalog.read"]) { IsInfrastructure = true },
            ModuleOperation.ForMethod<global::DERP.ModuleManagement.ModuleQueries>(CapabilityReferenceOperationId,
                "Inspect business capabilities", "Export the code-owned business-capability reference without opening a database.",
                ModuleOperationKind.Query, nameof(global::DERP.ModuleManagement.ModuleQueries.GetCapabilityReference),
                [typeof(global::DERP.ModuleManagement.CapabilityReferenceQuery), typeof(CancellationToken)], ["modules.catalog.read"]) with { IsInfrastructure = true },
            new("modules.schemas", "Get operation schemas", "Inspect only registered request/result contracts; shape is not execution permission.", ModuleOperationKind.Query,
                typeof(global::DERP.ModuleManagement.ModuleOperationAddress), typeof(global::DERP.ModuleManagement.ModuleOperationSchemas), ["modules.catalog.read"]) { IsInfrastructure = true }
        ],
        CliRoots = ["modules"],
        Dependencies = ["DERP.Abstractions"]
    };
}
