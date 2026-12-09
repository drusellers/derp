using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class LlmPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmCatalogQuery), "llm.catalog.read", "Read model catalog",
            "Read bounded provider/model reference metadata; not approval or readiness.", ModuleOperationKind.Query,
            nameof(global::DERP.Llm.LlmCatalogQuery.Read), [typeof(string), typeof(string), typeof(int), typeof(CancellationToken)],
            ["llm.permissions.read-llm"]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmApprovalOperations), "llm.llm-approval-operations.list", "List",
            "List through DERP.Llm.LlmApprovalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmApprovalOperations.List),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmApprovalOperations), "llm.llm-approval-operations.save", "Save",
            "Save through DERP.Llm.LlmApprovalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmApprovalOperations.Save),
            [typeof(global::System.String), typeof(global::DERP.Llm.SaveModelApproval), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmApprovalOperations), "llm.llm-approval-operations.test", "Test",
            "Test through DERP.Llm.LlmApprovalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmApprovalOperations.Test),
            [typeof(global::System.String), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::DERP.Llm.LlmHealthCheck), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmApprovalOperations), "llm.llm-approval-operations.catalog-matches", "Catalog Matches",
            "Catalog Matches through DERP.Llm.LlmApprovalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmApprovalOperations.CatalogMatches),
            [typeof(global::System.String), typeof(global::System.String), typeof(global::DERP.Llm.CatalogProvider)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmApprovalOperations), "llm.llm-approval-operations.effective", "Effective",
            "Effective through DERP.Llm.LlmApprovalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmApprovalOperations.Effective),
            [typeof(global::DERP.Llm.ApprovedModel), typeof(global::DERP.Llm.CatalogModel)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmCatalogOperations), "llm.llm-catalog-operations.status", "Status",
            "Status through DERP.Llm.LlmCatalogOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmCatalogOperations.Status),
            [typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmCatalogOperations), "llm.llm-catalog-operations.refresh", "Refresh",
            "Refresh through DERP.Llm.LlmCatalogOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmCatalogOperations.Refresh),
            [typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmProfileOperations), "llm.llm-profile-operations.list", "List",
            "List through DERP.Llm.LlmProfileOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmProfileOperations.List),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmProfileOperations), "llm.llm-profile-operations.save", "Save",
            "Save through DERP.Llm.LlmProfileOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmProfileOperations.Save),
            [typeof(global::System.String), typeof(global::DERP.Llm.LlmProfileEdit), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmProfileOperations), "llm.llm-profile-operations.set-default", "Set Default",
            "Set Default through DERP.Llm.LlmProfileOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmProfileOperations.SetDefault),
            [typeof(global::System.String), typeof(global::System.Nullable<global::System.Guid>), typeof(global::System.Nullable<global::System.Guid>), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmProfileOperations), "llm.llm-profile-operations.resolve", "Resolve",
            "Resolve through DERP.Llm.LlmProfileOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmProfileOperations.Resolve),
            [typeof(global::System.String), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmSettingsOperations), "llm.llm-settings-operations.read", "Read",
            "Read through DERP.Llm.LlmSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Llm.LlmSettingsOperations.Read),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmSettingsOperations), "llm.llm-settings-operations.save", "Save",
            "Save through DERP.Llm.LlmSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmSettingsOperations.Save),
            [typeof(global::System.String), typeof(global::DERP.Llm.SaveLlmSettings), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmSettingsOperations), "llm.llm-settings-operations.save-connections", "Save Connections",
            "Save Connections through DERP.Llm.LlmSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmSettingsOperations.SaveConnections),
            [typeof(global::System.String), typeof(global::DERP.Llm.SaveLlmConnections), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Llm.LlmSettingsOperations), "llm.llm-settings-operations.test", "Test",
            "Test through DERP.Llm.LlmSettingsOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Llm.LlmSettingsOperations.Test),
            [typeof(global::System.String), typeof(global::System.String), typeof(global::System.String), typeof(global::DERP.Llm.LlmHealthCheck), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("llm.permissions.manage-llm", "Resource authorization operation ManageLlm; evaluated by the owning service.", "ManageLlm"),
        new("llm.permissions.read-configuration", "Resource authorization operation ReadConfiguration; evaluated by the owning service.", "ReadConfiguration"),
        new("llm.permissions.read-llm", "Resource authorization operation ReadLlm; evaluated by the owning service.", "ReadLlm"),
        new("llm.permissions.refresh-llm-catalog", "Resource authorization operation RefreshLlmCatalog; evaluated by the owning service.", "RefreshLlmCatalog"),
        new("llm.permissions.test-llm-connection", "Resource authorization operation TestLlmConnection; evaluated by the owning service.", "TestLlmConnection"),
        new("llm.permissions.write-configuration", "Resource authorization operation WriteConfiguration; evaluated by the owning service.", "WriteConfiguration"),
    ]);
}
