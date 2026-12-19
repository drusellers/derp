using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class WarehouseManagementPublicSurface
{
    internal static BusinessCapabilityDefinition ConfirmPick { get; } = new(
        new("wms.warehouse-execution.confirm-pick"), "Confirm a pick", "Record the outcome and quantity of a pick against outbound warehouse work.");

    public const string ConfirmPickOperationId = "wms.warehouse-execution.warehouse-execution-operations.confirm-pick";

    internal static ModuleOperationDefinition ConfirmPickOperation { get; } =
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), ConfirmPickOperationId, "Confirm Pick",
            "Confirm Pick through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.ConfirmPick),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::DERP.WarehouseManagement.PickConfirmationKind), typeof(global::System.Decimal), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)])
            with
            {
                BusinessCapabilityId = ConfirmPick.Id,
                Permissions = Array.AsReadOnly(new[] { "wms.warehouse-execution.permissions.confirm-pick-warehouse-work" }),
                InterfaceExpectations = Array.AsReadOnly<ModuleInterfaceExpectation>(
                [
                    new(ModuleInterface.Cli, InterfaceExpectation.Required),
                    new(ModuleInterface.Http, InterfaceExpectation.Required),
                    new(ModuleInterface.Ui, InterfaceExpectation.Required),
                    new(ModuleInterface.Mcp, InterfaceExpectation.Excluded, "Pick confirmation is not exposed as an MCP mutation.")
                ])
            };

    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.create", "Create",
            "Create through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Create),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Collections.Generic.IReadOnlyList<global::DERP.WarehouseManagement.WorkAllocation>), typeof(global::System.Boolean), typeof(global::System.Boolean), typeof(global::System.Nullable<global::System.Guid>), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.release", "Release",
            "Release through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Release),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.assign", "Assign",
            "Assign through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Assign),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.claim", "Claim",
            "Claim through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Claim),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.start", "Start",
            "Start through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Start),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ConfirmPickOperation,
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.add-carton", "Add Carton",
            "Add Carton through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.AddCarton),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.pack", "Pack",
            "Pack through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Pack),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Decimal), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.close-carton", "Close Carton",
            "Close Carton through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.CloseCarton),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.ready", "Ready",
            "Ready through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Ready),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.reopen", "Reopen",
            "Reopen through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Reopen),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.cancel", "Cancel",
            "Cancel through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Cancel),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.dispatch", "Dispatch",
            "Dispatch through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Dispatch),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.inspect", "Inspect",
            "Inspect through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Inspect),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.get", "Get",
            "Get through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.outbound-queue", "Outbound Queue",
            "Outbound Queue through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.OutboundQueue),
            [typeof(global::System.Guid), typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.work-queue", "Work Queue",
            "Work Queue through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.WorkQueue),
            [typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.WarehouseManagement.WarehouseExecutionOperations), "wms.warehouse-execution.warehouse-execution-operations.set-policy", "Set Policy",
            "Set Policy through DERP.WarehouseManagement.WarehouseExecutionOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.WarehouseManagement.WarehouseExecutionOperations.SetPolicy),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("wms.warehouse-execution.permissions.add-carton-warehouse-work", "Resource authorization operation AddCartonWarehouseWork; evaluated by the owning service.", "AddCartonWarehouseWork"),
        new("wms.warehouse-execution.permissions.allocate-warehouse-work", "Resource authorization operation AllocateWarehouseWork; evaluated by the owning service.", "AllocateWarehouseWork"),
        new("wms.warehouse-execution.permissions.assign-warehouse-work", "Resource authorization operation AssignWarehouseWork; evaluated by the owning service.", "AssignWarehouseWork"),
        new("wms.warehouse-execution.permissions.cancel-warehouse-work", "Resource authorization operation CancelWarehouseWork; evaluated by the owning service.", "CancelWarehouseWork"),
        new("wms.warehouse-execution.permissions.claim-warehouse-work", "Resource authorization operation ClaimWarehouseWork; evaluated by the owning service.", "ClaimWarehouseWork"),
        new("wms.warehouse-execution.permissions.close-carton-warehouse-work", "Resource authorization operation CloseCartonWarehouseWork; evaluated by the owning service.", "CloseCartonWarehouseWork"),
        new("wms.warehouse-execution.permissions.confirm-pick-warehouse-work", "Resource authorization operation ConfirmPickWarehouseWork; evaluated by the owning service.", "ConfirmPickWarehouseWork"),
        new("wms.warehouse-execution.permissions.create-warehouse-shipment", "Resource authorization operation CreateWarehouseShipment; evaluated by the owning service.", "CreateWarehouseShipment"),
        new("wms.warehouse-execution.permissions.dispatch-warehouse-work", "Resource authorization operation DispatchWarehouseWork; evaluated by the owning service.", "DispatchWarehouseWork"),
        new("wms.warehouse-execution.permissions.maintain-warehouse-execution-policy", "Resource authorization operation MaintainWarehouseExecutionPolicy; evaluated by the owning service.", "MaintainWarehouseExecutionPolicy"),
        new("wms.warehouse-execution.permissions.pack-warehouse-work", "Resource authorization operation PackWarehouseWork; evaluated by the owning service.", "PackWarehouseWork"),
        new("wms.warehouse-execution.permissions.read-allocation", "Resource authorization operation ReadAllocation; evaluated by the owning service.", "ReadAllocation"),
        new("wms.warehouse-execution.permissions.read-stock", "Resource authorization operation ReadStock; evaluated by the owning service.", "ReadStock"),
        new("wms.warehouse-execution.permissions.read-warehouse-work", "Resource authorization operation ReadWarehouseWork; evaluated by the owning service.", "ReadWarehouseWork"),
        new("wms.warehouse-execution.permissions.ready-warehouse-work", "Resource authorization operation ReadyWarehouseWork; evaluated by the owning service.", "ReadyWarehouseWork"),
        new("wms.warehouse-execution.permissions.release-allocation", "Resource authorization operation ReleaseAllocation; evaluated by the owning service.", "ReleaseAllocation"),
        new("wms.warehouse-execution.permissions.release-warehouse-work", "Resource authorization operation ReleaseWarehouseWork; evaluated by the owning service.", "ReleaseWarehouseWork"),
        new("wms.warehouse-execution.permissions.reopen-warehouse-work", "Resource authorization operation ReopenWarehouseWork; evaluated by the owning service.", "ReopenWarehouseWork"),
        new("wms.warehouse-execution.permissions.start-warehouse-work", "Resource authorization operation StartWarehouseWork; evaluated by the owning service.", "StartWarehouseWork"),
    ]);
}
