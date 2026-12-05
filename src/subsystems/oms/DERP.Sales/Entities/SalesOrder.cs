using DERP.Data;
using DERP.Abstractions;

namespace DERP.Sales;

/// <summary>A sales document, not an invoice or a GL posting.</summary>
public sealed partial class SalesOrder : Entity<Guid>
{
    private readonly List<SalesOrderLine> lines = [];
    private SalesOrder() { }

    public SalesOrder(Guid customerId, DateOnly orderDate, string? customerPurchaseOrderNumber = null)
    {
        if (customerId == Guid.Empty)
            throw new ArgumentException("A customer is required.", nameof(customerId));
        Id = Guid.NewGuid();
        CustomerId = customerId;
        OrderDate = orderDate;
        CustomerPurchaseOrderNumber = NormalizeCustomerPurchaseOrderNumber(customerPurchaseOrderNumber);
    }

    public OrderStatus Status { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public string? CustomerPurchaseOrderNumber { get; private set; }

    public static string? NormalizeCustomerPurchaseOrderNumber(string? value)
    {
        var number = value?.Trim();
        if (string.IsNullOrEmpty(number)) return null;
        if (number.Length > 50) throw new ArgumentException("Customer purchase order number must fit 50 characters.", nameof(value));
        return number;
    }

    public DecisionEvaluation EvaluateSubmission(bool customerActive, bool permitted, bool creditAllowed = true, bool approval = false) => (approval ? ApprovalGraph : SubmissionGraph).Evaluate(id => id switch
    {
        "permitted" => permitted,
        "draft" => Status == (approval ? OrderStatus.PendingApproval : OrderStatus.Draft),
        "customer_active" => customerActive,
        "has_lines" => lines.Count > 0,
        "tax_ready" => !TaxRequired || CurrentTaxCalculationId is not null,
        "credit" => creditAllowed,
        _ => throw new InvalidOperationException("Unknown submission decision.")
    });

    public DecisionEvaluation Submit(bool customerActive, bool permitted, bool creditAllowed = true)
    {
        var result = EvaluateSubmission(customerActive, permitted, creditAllowed);
        if (result.Outcome == "submitted") Status = OrderStatus.PendingApproval;
        return result;
    }

    public void Revise()
    {
        Require(OrderStatus.Rejected);
        Status = OrderStatus.Draft;
    }

    public void Cancel()
    {
        if (Status is not (OrderStatus.Draft or OrderStatus.Rejected or OrderStatus.Accepted or OrderStatus.PendingApproval))
            throw new InvalidOperationException("Only draft, rejected or accepted orders can be cancelled.");
        Status = OrderStatus.Cancelled;
    }

    public void Close()
    {
        Require(OrderStatus.Accepted);
        Status = OrderStatus.Closed;
    }

    public void ChangeLine(Guid lineId, decimal quantity, decimal unitPrice)
    {
        Require(OrderStatus.Draft);
        var line = lines.Single(l => l.Id == lineId);
        SalesOrderLine.ValidateAmount(quantity, true, nameof(quantity));
        SalesOrderLine.ValidateAmount(unitPrice, false, nameof(unitPrice));
        Money(Subtotal - decimal.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero)
            + decimal.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero) + ShippingAmount);
        line.Change(quantity, unitPrice);
        Reprice();
    }

    public void RemoveLine(Guid lineId)
    {
        Require(OrderStatus.Draft);
        var line = lines.SingleOrDefault(l => l.Id == lineId)
            ?? throw new ArgumentException("Select an existing order line.", nameof(lineId));
        lines.Remove(line);
        Reprice();
    }

    private void Require(OrderStatus status)
    {
        if (Status != status) throw new InvalidOperationException($"Order must be {status}.");
    }

    public static DecisionGraph LegacySubmissionGraph { get; } = new("SubmitOrder", 1, "permitted",
        Array.AsReadOnly(new DecisionNode[]
        {
            new("permitted", "Actor may submit this order?", "draft", "denied"),
            new("draft", "Order is draft?", "customer_active", "blocked"),
            new("customer_active", "Customer is active?", "has_lines", "rejected"),
            new("has_lines", "Order has at least one line?", "accepted", "rejected")
        }), Array.AsReadOnly(new DecisionOutcome[]
        {
            new("accepted", "Accept order"), new("rejected", "Reject order"),
            new("denied", "Permission denied; unchanged"), new("blocked", "Invalid state; unchanged")
        }));
    public static DecisionGraph TaxSubmissionGraph { get; } = new("SubmitOrder", 2, LegacySubmissionGraph.Start,
        Array.AsReadOnly(LegacySubmissionGraph.Nodes.Select(n => n.Id == "has_lines" ? n with { Yes = "tax_ready" } : n)
            .Append(new DecisionNode("tax_ready", "Delivery tax calculation is current?", "accepted", "blocked")).ToArray()), LegacySubmissionGraph.Outcomes);
    public static DecisionGraph CreditSubmissionGraph { get; } = new("SubmitOrder", 3, TaxSubmissionGraph.Start,
        Array.AsReadOnly(TaxSubmissionGraph.Nodes.Select(n => n.Id == "tax_ready" ? n with { Yes = "credit" } : n)
            .Append(new DecisionNode("credit", "PREPAY commitment or projected customer exposure is within credit limit?", "accepted", "rejected")).ToArray()),
        TaxSubmissionGraph.Outcomes);

    // Historical submission definitions remain unchanged; new submissions wait for a reviewer.
    public static DecisionGraph SubmissionGraph { get; } = ReviewGraph("SubmitOrder", 4, CreditSubmissionGraph, false);
    public static DecisionGraph ApprovalGraph { get; } = ReviewGraph("ApproveOrder", 1, CreditSubmissionGraph, true);

    private static DecisionGraph ReviewGraph(string verb, int version, DecisionGraph prior, bool approval) =>
        new(verb, version, prior.Start, Array.AsReadOnly(prior.Nodes.Select(n => n with
        {
            Label = n.Id == "permitted" ? "Actor may perform this operation?" : n.Id == "draft" && approval ? "Order is pending approval?" : n.Label,
            Yes = n.Yes == "accepted" ? approval ? "accepted" : "submitted" : n.Yes,
            No = n.No == "rejected" ? "blocked" : n.No
        }).ToArray()), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(approval ? "accepted" : "submitted", approval ? "Approve order" : "Submitted; awaiting approval"),
            new("blocked", "Correct the failed checks; unchanged"), new("denied", "Permission denied; unchanged")
        }));

    public void Approve()
    {
        Require(OrderStatus.PendingApproval);
        Status = OrderStatus.Accepted;
    }

    public void ReturnForChanges()
    {
        Require(OrderStatus.PendingApproval);
        Status = OrderStatus.Rejected;
    }

    public void WithdrawSubmission()
    {
        Require(OrderStatus.PendingApproval);
        Status = OrderStatus.Draft;
    }

    public void ChangeHeader(DateOnly date, string? customerPurchaseOrderNumber)
    {
        Require(OrderStatus.Draft);
        if (date == default) throw new ArgumentException("An order date is required.");
        CustomerPurchaseOrderNumber = NormalizeCustomerPurchaseOrderNumber(customerPurchaseOrderNumber);
        if (OrderDate != date) { CurrentFreightCalculationId = null; Reprice(); }
        OrderDate = date;
    }

    public Guid CustomerId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyCollection<SalesOrderLine> Lines => lines.AsReadOnly();

    /// <summary>Pass the agreed price explicitly; later item price changes must not reprice this line.</summary>
    public SalesOrderLine AddLine(Guid itemId, decimal quantity, decimal unitPrice)
    {
        Require(OrderStatus.Draft);
        var lineNumber = lines.Count == 0 ? 1 : checked(lines.Max(l => l.LineNumber) + 1);
        var line = new SalesOrderLine(Id, lineNumber, itemId, quantity, unitPrice);
        Money(Subtotal + decimal.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero) + ShippingAmount);
        lines.Add(line);
        Reprice();
        return line;
    }
}
