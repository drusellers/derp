using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class StockPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.graph", "Graph",
            "Graph through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Stock.StockOperations.Graph),
            [typeof(global::System.Int32)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.receive", "Receive",
            "Receive through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Stock.StockOperations.Receive),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Decimal), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.issue", "Issue",
            "Issue through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Stock.StockOperations.Issue),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Decimal), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.adjust", "Adjust",
            "Adjust through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Stock.StockOperations.Adjust),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Decimal), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.transfer", "Transfer",
            "Transfer through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Stock.StockOperations.Transfer),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Decimal), typeof(global::System.DateOnly), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.post", "Post",
            "Post through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Stock.StockOperations.Post),
            [typeof(global::DERP.Stock.StockRequest), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.explain", "Explain",
            "Explain through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Stock.StockOperations.Explain),
            [typeof(global::DERP.Stock.StockRequest), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.on-hand", "On Hand",
            "On Hand through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Stock.StockOperations.OnHand),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.availability", "Availability",
            "Availability through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Stock.StockOperations.Availability),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Stock.StockOperations), "wms.stock.stock-operations.history", "History",
            "History through DERP.Stock.StockOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Stock.StockOperations.History),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("wms.stock.permissions.adjustment", "Resource authorization operation Adjustment; evaluated by the owning service.", "Adjustment"),
        new("wms.stock.permissions.consume-allocation", "Resource authorization operation ConsumeAllocation; evaluated by the owning service.", "ConsumeAllocation"),
        new("wms.stock.permissions.issue", "Resource authorization operation Issue; evaluated by the owning service.", "Issue"),
        new("wms.stock.permissions.move-allocation", "Resource authorization operation MoveAllocation; evaluated by the owning service.", "MoveAllocation"),
        new("wms.stock.permissions.read-stock", "Resource authorization operation ReadStock; evaluated by the owning service.", "ReadStock"),
        new("wms.stock.permissions.read-stock-history", "Resource authorization operation ReadStockHistory; evaluated by the owning service.", "ReadStockHistory"),
        new("wms.stock.permissions.receipt", "Resource authorization operation Receipt; evaluated by the owning service.", "Receipt"),
        new("wms.stock.permissions.transfer", "Resource authorization operation Transfer; evaluated by the owning service.", "Transfer"),
    ]);
}
