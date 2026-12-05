using DERP.Abstractions;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    public static DecisionGraph OperationGraph(string operation, int? version = null)
    {
        if (operation == "SaveOrderDraft")
        {
            if (version is not (null or 1)) throw new ArgumentException("Unknown draft edit graph version.");
            return DraftEditGraph;
        }
        if (operation is "SubmitOrder" or "ReviseOrder" or "CancelOrder" or "CloseOrder" or "ApproveOrder" or "ReturnOrder" or "WithdrawOrder") return OrderGraph(operation, version);
        var currentVersion = operation == "ShipOrder" ? 4 : operation == "QuoteOrderFreight" ? 3 : operation is "AssignOrderPayment" or "AllocateAndShip" ? 2 : operation is "PostInvoice" or "PrepareInvoice" or "ScheduleOrderLine" or "AddOrderLine" or "ChangeOrderLine" or "SetOrderDelivery" ? 2 : 1;
        if (version is not null && (version < 1 || version > currentVersion)) throw new ArgumentException("Unknown sales graph version.", nameof(version));
        (string Id, string Label)[] checks = operation switch
        {
            "AssignOrderPayment" => [("state", (version ?? currentVersion) >= 2 ? "Order is draft, pending approval or accepted?" : "Order is draft or accepted?"), ("payment", "Payment is posted for this customer?"),
                ("available", "Entire payment is unassigned and not applied to another order?"), ("values", "Payment method is supplied?")],
            "ScheduleOrderLine" => [("state", "Order is draft or accepted?"), ("line", "Line belongs to order?"),
                ("schedule", "WarehouseFacility exists and need date is on or after order date?")],
            "AllocateStock" => [("state", "Order is accepted?"), ("selection", "Positive selected quantities belong to this order?"),
                ("schedule", "Selected active bins belong to the scheduled active warehouse?"),
                ("available", "Unallocated bin stock and unallocated unshipped demand cover the grant?")],
            "ReleaseAllocation" => [("grants", "Every selected grant belongs to this order?"),
                ("quantity", "Positive release quantities do not exceed outstanding grants?")],
            "ShipOrder" or "AllocateAndShip" => [("state", "Order is accepted?"), ("selection", "Positive selected quantities belong to order?"),
                ("remaining", "Quantities do not exceed unshipped demand?"), ("date", "Shipment date is on or after order date?"),
                ("stock", "Selected warehouses exist and pooled item/warehouse stock covers the selection?")],
            "QuoteOrderFreight" => [("state", "Order is draft?"), ("addresses", "Active origin and customer-owned addresses are complete?"),
                ("current", "Order and address versions still match the quote?")],
            "SetOrderDelivery" => [("state", "Order is draft?"), ("addresses", "Active addresses belong to this customer?"), ("values", "Shipping charge is valid?")],
            "CalculateOrderTax" => [("state", "Order is draft?"), ("inputs", "Delivery and nonempty lines are configured?"), ("current", "Order still matches the quoted version?")],
            "CreateOrder" => [("valid", "Order ID and date are valid?"), ("customer", "Customer exists?")],
            "RemoveOrderLine" => [("state", "Order is draft?"), ("line", "Line belongs to order?"),
                ("unreferenced", "Line has no retained tax evidence? Tax-referenced lines cannot be deleted.")],
            "AddOrderLine" when (version ?? currentVersion) >= 2 => [("state", "Order is draft?"),
                ("item", "Item exists with a standard price?"), ("values", "Quantity and supplied or default price are valid?")],
            "ChangeOrderLine" when (version ?? currentVersion) >= 2 => [("state", "Order is draft?"),
                ("line", "Line belongs to order?"), ("item", "Item exists with a standard price?"),
                ("values", "Quantity and supplied or default price are valid?")],
            "AddOrderLine" or "ChangeOrderLine" => [("state", "Order is draft?"), ("values", "Line quantities and price are valid?")],
            "PrepareInvoice" => [("state", "Order is accepted?"), ("selection", "Selected lines belong to this order?"),
                ("quantity", "At least one positive quantity is available, with no overbilling?")],
            "CancelDraftInvoice" => [("state", "Invoice is draft?")],
            "PostInvoice" => [("state", "Invoice is draft?"), ("total", "Complete invoice has a positive total?"),
                ("accounts", "AR, revenue and cash accounts are distinct, active and correctly typed?")],
            "RecordReceipt" => [("customer", "Customer exists?"), ("values", "Receipt date, amount and reference are valid?")],
            "PostReceipt" => [("state", "Receipt is draft?"), ("accounts", "AR, revenue and cash accounts are distinct, active and correctly typed?")],
            "ApplyReceipt" => [("documents", "Invoice and receipt are posted?"), ("customer", "Documents belong to the same customer?"),
                ("date", "Application is on or after both accounting dates?"), ("amount", "Positive application fits both available balances?")],
            _ => throw new ArgumentException("Unknown business operation.", nameof(operation))
        };
        if (operation == "QuoteOrderFreight" && (version ?? currentVersion) >= 2)
            checks = checks.Append(("service", (version ?? currentVersion) >= 3
                ? "Ship Via routing or direct offering is active, eligible and unchanged since quoting?"
                : "Selected carrier/service level is active and its quoted configuration is unchanged?")).ToArray();
        if (operation is "ShipOrder" or "AllocateAndShip" && (operation == "AllocateAndShip" || (version ?? currentVersion) >= 2))
            checks = checks.Append(("credit", "Current credit permits release or this PREPAY order is fully funded?")).ToArray();
        if (operation is "ShipOrder" or "AllocateAndShip" && (operation == "AllocateAndShip" || (version ?? currentVersion) >= 3))
            checks = checks.Append(("allocations", "Outstanding grants for these order lines and bins cover every selected quantity?")).ToArray();
        if (operation == "ShipOrder" && (version ?? currentVersion) >= 4 || operation == "AllocateAndShip" && (version ?? currentVersion) >= 2)
            checks = checks.Append(("execution", "Required warehouse picking and packing controls are satisfied by the execution path?")).ToArray();
        if (operation == "ScheduleOrderLine" && (version ?? currentVersion) >= 2)
            checks = checks.Append(("allocations", "Warehouse is unchanged or outstanding allocations were explicitly released?")).ToArray();
        if (operation == "PostInvoice" && (version ?? currentVersion) >= 2)
            checks = checks.Append(("charge_accounts", "Tax payable and freight revenue mappings are valid when charged?")).ToArray();
        if (operation == "PrepareInvoice" && (version ?? currentVersion) >= 2)
            checks = checks.Append(("rounding", "Split line amounts reconcile without overbilling or stranding pennies?")).ToArray();
        var success = Success(operation);
        var nodes = new List<DecisionNode> { new("permitted", "Actor may perform this operation?", checks[0].Id, "denied") };
        for (var index = 0; index < checks.Length; index++)
            nodes.Add(new(checks[index].Id, checks[index].Label, index + 1 == checks.Length ? success : checks[index + 1].Id, "blocked"));
        return new(operation, version ?? currentVersion, "permitted", nodes.AsReadOnly(), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(success, success), new("denied", "Permission denied; unchanged"), new("blocked", "Preconditions not satisfied; unchanged")
        }));
    }

    private static string Success(string operation) => operation switch
    {
        "AssignOrderPayment" => "assigned",
        "QuoteOrderFreight" => "quoted",
        "SetOrderDelivery" => "delivery_set", "CalculateOrderTax" => "calculated",
        "ShipOrder" or "AllocateAndShip" => "shipped", "ScheduleOrderLine" => "scheduled",
        "AllocateStock" => "allocated", "ReleaseAllocation" => "released",
        "CreateOrder" => "created", "AddOrderLine" or "ChangeOrderLine" or "RemoveOrderLine" => "edited",
        "PrepareInvoice" => "prepared", "CancelDraftInvoice" => "cancelled", "RecordReceipt" => "recorded",
        "PostInvoice" or "PostReceipt" => "posted", "ApplyReceipt" => "applied",
        _ => throw new ArgumentException("Unknown business operation.", nameof(operation))
    };

    private static DecisionEvaluation RequireReady(string operation, DecisionEvaluation evaluation)
    {
        if (evaluation.Outcome != Success(operation)) throw new OperationBlockedException(operation, evaluation);
        return evaluation;
    }

    private static DecisionEvaluation Decide(string operation, params (string Id, bool Value)[] facts)
    {
        var values = facts.ToDictionary(f => f.Id, f => f.Value);
        var evaluation = OperationGraph(operation).Evaluate(id => id == "permitted" || values[id]);
        return RequireReady(operation, evaluation);
    }
}
