using DERP.Abstractions;

namespace DERP.Accounting;

/// <summary>Business rejection with the same decision trace used to render the operation graph.</summary>
public sealed class OperationBlockedException(string operation, DecisionEvaluation evaluation)
    : InvalidOperationException($"{operation} blocked: {evaluation.Steps.FirstOrDefault(s => s.State == DecisionState.Failed)?.Explanation}")
{
    public string Operation { get; } = operation;
    public DecisionEvaluation Evaluation { get; } = evaluation;
}

public sealed partial class SalesAccounting
{
    public static DecisionGraph OperationGraph(string operation, int? version = null)
    {
        if (operation is "SubmitOrder" or "ReviseOrder" or "CancelOrder" or "CloseOrder") return OrderGraph(operation, version);
        if (version is not (null or 1)) throw new ArgumentException("Unknown sales graph version.", nameof(version));
        (string Id, string Label)[] checks = operation switch
        {
            "ScheduleOrderLine" => [("state", "Order is draft or accepted?"), ("line", "Line belongs to order?"),
                ("schedule", "Location exists and need date is on or after order date?")],
            "ShipOrder" => [("state", "Order is accepted?"), ("selection", "Positive selected quantities belong to order?"),
                ("remaining", "Quantities do not exceed unshipped demand?"), ("date", "Shipment date is on or after order date?"),
                ("stock", "Selected locations exist and pooled item/location stock covers the selection?")],
            "CreateOrder" => [("valid", "Order ID and date are valid?"), ("customer", "Customer exists?")],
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
        var success = Success(operation);
        var nodes = new List<DecisionNode> { new("permitted", "Actor may perform this operation?", checks[0].Id, "denied") };
        for (var index = 0; index < checks.Length; index++)
            nodes.Add(new(checks[index].Id, checks[index].Label, index + 1 == checks.Length ? success : checks[index + 1].Id, "blocked"));
        return new(operation, 1, "permitted", nodes.AsReadOnly(), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(success, success), new("denied", "Permission denied; unchanged"), new("blocked", "Preconditions not satisfied; unchanged")
        }));
    }

    private static string Success(string operation) => operation switch
    {
        "ShipOrder" => "shipped", "ScheduleOrderLine" => "scheduled",
        "CreateOrder" => "created", "AddOrderLine" or "ChangeOrderLine" => "edited",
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
