using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class PlanningPublicSurface
{
    internal static BusinessCapabilityDefinition EstimateDraftLinePromise { get; } = new(
        new("ims.planning.estimate-draft-line-promise"), "Estimate draft line promise dates",
        "Estimate when draft sales lines can be supplied from available stock or supplier lead time without reserving inventory.");

    internal static ModuleOperationDefinition EstimateDraftLines { get; } =
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.AvailableToPromiseInquiry), "ims.planning.available-to-promise-inquiry.estimate-draft-lines",
            "Estimate Draft Line Promise Dates", "Preview draft line dates using authorized inventory and supplier facts.",
            ModuleOperationKind.Query, nameof(global::DERP.Planning.AvailableToPromiseInquiry.EstimateDraftLines),
            [typeof(IReadOnlyList<global::DERP.Planning.DraftPromiseLine>), typeof(CancellationToken)])
            with
            {
                BusinessCapabilityId = EstimateDraftLinePromise.Id,
                Permissions = Array.AsReadOnly(new[] { "ims.planning.permissions.read-planning", "ims.planning.permissions.read-stock" })
            };

    internal static BusinessCapabilityDefinition ViewCurrentAvailability { get; } = new(
        new("ims.planning.view-current-availability"), "View current item availability",
        "See how much posted stock can be promised now after outstanding sales demand at each warehouse.");

    public static ModuleOperationDefinition ReadCurrentAvailability { get; } =
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.AvailableToPromiseInquiry), "ims.planning.available-to-promise-inquiry.read-current",
            "Read Current Item Availability", "Read authorized posted stock and outstanding sales demand by warehouse.",
            ModuleOperationKind.Query, nameof(global::DERP.Planning.AvailableToPromiseInquiry.ReadCurrent), [typeof(Guid), typeof(CancellationToken)])
            with { BusinessCapabilityId = ViewCurrentAvailability.Id };

    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.AvailableToPromiseInquiry), "ims.planning.available-to-promise-inquiry.read", "Read",
            "Read through DERP.Planning.AvailableToPromiseInquiry. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.AvailableToPromiseInquiry.Read),
            [typeof(global::System.Collections.Generic.IReadOnlyList<global::System.Guid>), typeof(global::System.Threading.CancellationToken)]),
        EstimateDraftLines,
        ReadCurrentAvailability,
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.InventoryPlanningInquiry), "ims.planning.inventory-planning-inquiry.read", "Read",
            "Read through DERP.Planning.InventoryPlanningInquiry. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.InventoryPlanningInquiry.Read),
            [typeof(global::DERP.Planning.InventoryPlanningRequest), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PlanningOperations), "ims.planning.planning-operations.preview-shortages", "Preview Shortages",
            "Preview Shortages through DERP.Planning.PlanningOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PlanningOperations.PreviewShortages),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.DateOnly), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.graph", "Graph",
            "Graph through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.Graph),
            [typeof(global::System.String), typeof(global::System.Int32)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.preview", "Preview",
            "Preview through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.Preview),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.DateOnly), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.list", "List",
            "List through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.List),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::System.Int32), typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.outstanding-work", "Outstanding Work",
            "Outstanding Work through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.OutstandingWork),
            [typeof(global::System.Int32), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.detail", "Detail",
            "Detail through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.Detail),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.explain-refresh", "Explain Refresh",
            "Explain Refresh through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.ExplainRefresh),
            [typeof(global::DERP.Planning.ProposalRefresh), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.explain-conversion", "Explain Conversion",
            "Explain Conversion through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Planning.PurchaseProposalOperations.ExplainConversion),
            [typeof(global::DERP.Planning.ProposalConversion), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.refresh", "Refresh",
            "Refresh through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Planning.PurchaseProposalOperations.Refresh),
            [typeof(global::DERP.Planning.ProposalRefresh), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Planning.PurchaseProposalOperations), "ims.planning.purchase-proposal-operations.convert", "Convert",
            "Convert through DERP.Planning.PurchaseProposalOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Planning.PurchaseProposalOperations.Convert),
            [typeof(global::DERP.Planning.ProposalConversion), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("ims.planning.permissions.add-purchase-order-line", "Resource authorization operation AddPurchaseOrderLine; evaluated by the owning service.", "AddPurchaseOrderLine"),
        new("ims.planning.permissions.convert-purchase-proposal", "Resource authorization operation ConvertPurchaseProposal; evaluated by the owning service.", "ConvertPurchaseProposal"),
        new("ims.planning.permissions.convert-purchase-proposals", "Resource authorization operation ConvertPurchaseProposals; evaluated by the owning service.", "ConvertPurchaseProposals"),
        new("ims.planning.permissions.create-purchase-order", "Resource authorization operation CreatePurchaseOrder; evaluated by the owning service.", "CreatePurchaseOrder"),
        new("ims.planning.permissions.read-order", "Resource authorization operation ReadOrder; evaluated by the owning service.", "ReadOrder"),
        new("ims.planning.permissions.read-planning", "Resource authorization operation ReadPlanning; evaluated by the owning service.", "ReadPlanning"),
        new("ims.planning.permissions.read-purchase-order", "Resource authorization operation ReadPurchaseOrder; evaluated by the owning service.", "ReadPurchaseOrder"),
        new("ims.planning.permissions.read-purchase-proposal", "Resource authorization operation ReadPurchaseProposal; evaluated by the owning service.", "ReadPurchaseProposal"),
        new("ims.planning.permissions.read-stock", "Resource authorization operation ReadStock; evaluated by the owning service.", "ReadStock"),
        new("ims.planning.permissions.read-supplier-items", "Resource authorization operation ReadSupplierItems; evaluated by the owning service.", "ReadSupplierItems"),
        new("ims.planning.permissions.read-vendor", "Resource authorization operation ReadVendor; evaluated by the owning service.", "ReadVendor"),
        new("ims.planning.permissions.refresh-purchase-proposals", "Resource authorization operation RefreshPurchaseProposals; evaluated by the owning service.", "RefreshPurchaseProposals"),
        new("ims.planning.permissions.schedule-purchase-order-line", "Resource authorization operation SchedulePurchaseOrderLine; evaluated by the owning service.", "SchedulePurchaseOrderLine"),
    ]);
}
