using DERP.Data;
using DERP.Abstractions;

namespace DERP.Purchasing;

/// <summary>A purchase commitment, not a vendor invoice, receipt or GL posting.</summary>
public sealed class PurchaseOrder : Entity<Guid>
{
    private readonly List<PurchaseOrderLine> lines = [];
    private PurchaseOrder() { }

    public PurchaseOrder(Guid vendorId, DateOnly orderDate)
    {
        if (vendorId == Guid.Empty)
            throw new ArgumentException("A vendor is required.", nameof(vendorId));
        Id = Guid.NewGuid();
        VendorId = vendorId;
        OrderDate = orderDate;
    }

    public PurchaseOrderStatus Status { get; private set; }
    public string Number { get; private set; } = string.Empty;

    public static DecisionGraph LegacySubmissionGraph { get; } = new("SubmitPurchaseOrder", 1, "draft",
        Array.AsReadOnly(new DecisionNode[]
        {
            new("draft", "Purchase order is draft?", "vendor", "blocked"),
            new("vendor", "Vendor is active for new commitments?", "lines", "rejected"),
            new("lines", "Purchase order has lines?", "accepted", "rejected")
        }), Array.AsReadOnly(new DecisionOutcome[]
        {
            new("accepted", "Accept purchase order"), new("rejected", "Reject purchase order"), new("blocked", "Invalid state")
        }));

    public static DecisionGraph PermissionSubmissionGraph { get; } = new("SubmitPurchaseOrder", 2, "permitted",
        Array.AsReadOnly(new[] { new DecisionNode("permitted", "Actor may submit this purchase order?", LegacySubmissionGraph.Start, "denied") }
            .Concat(LegacySubmissionGraph.Nodes).ToArray()),
        Array.AsReadOnly(LegacySubmissionGraph.Outcomes.Append(new DecisionOutcome("denied", "Permission denied; unchanged")).ToArray()));

    public static DecisionGraph CreditSubmissionGraph { get; } = new("SubmitPurchaseOrder", 3, PermissionSubmissionGraph.Start,
        Array.AsReadOnly(PermissionSubmissionGraph.Nodes.Select(n => n.Id == "lines" ? n with { Yes = "credit" } : n)
            .Append(new DecisionNode("credit", "PREPAY commitment or projected supplier exposure is within supplier credit limit?", "accepted", "rejected")).ToArray()),
        PermissionSubmissionGraph.Outcomes);

    public static DecisionGraph SubmissionGraph { get; } = new("SubmitPurchaseOrder", 4, CreditSubmissionGraph.Start,
        Array.AsReadOnly(CreditSubmissionGraph.Nodes.Select(n => n.Id == "lines" ? n with { Yes = "supplier" } : n)
            .Append(new DecisionNode("supplier", "Every item is linked to this vendor?", "credit", "rejected")).ToArray()),
        CreditSubmissionGraph.Outcomes);

    public DecisionEvaluation EvaluateSubmission(bool vendorActive, bool permitted = true, bool creditAllowed = true,
        bool supplierLinked = true) => SubmissionGraph.Evaluate(id => id switch
    {
        "permitted" => permitted,
        "draft" => Status == PurchaseOrderStatus.Draft,
        "vendor" => vendorActive,
        "lines" => lines.Count > 0,
        "credit" => creditAllowed,
        "supplier" => supplierLinked,
        _ => throw new InvalidOperationException("Unknown purchasing decision.")
    });

    public DecisionEvaluation Submit(bool vendorActive, bool permitted = true, bool creditAllowed = true, bool supplierLinked = true)
    {
        var result = EvaluateSubmission(vendorActive, permitted, creditAllowed, supplierLinked);
        if (result.Outcome == "accepted") Status = PurchaseOrderStatus.Accepted;
        if (result.Outcome == "rejected") Status = PurchaseOrderStatus.Rejected;
        return result;
    }

    public void Revise() { Require(PurchaseOrderStatus.Rejected); Status = PurchaseOrderStatus.Draft; }
    public void Close() { Require(PurchaseOrderStatus.Accepted); Status = PurchaseOrderStatus.Closed; }
    public void Cancel()
    {
        if (Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted or PurchaseOrderStatus.Rejected))
            throw new InvalidOperationException("Purchase order cannot be cancelled in this state.");
        Status = PurchaseOrderStatus.Cancelled;
    }
    public void ChangeLine(Guid lineId, decimal quantity, decimal unitCost)
    {
        Require(PurchaseOrderStatus.Draft);
        lines.Single(l => l.Id == lineId).Change(quantity, unitCost);
    }
    private void Require(PurchaseOrderStatus status)
    {
        if (Status != status) throw new InvalidOperationException($"Purchase order must be {status}.");
    }
    public Guid VendorId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyCollection<PurchaseOrderLine> Lines => lines.AsReadOnly();

    /// <summary>Pass the agreed unit cost explicitly; item master changes must not change this snapshot.</summary>
    public PurchaseOrderLine AddLine(Guid itemId, decimal quantity, decimal unitCost, string? vendorItemNumber = null)
    {
        Require(PurchaseOrderStatus.Draft);
        var lineNumber = lines.Count == 0 ? 1 : checked(lines.Max(l => l.LineNumber) + 1);
        var line = new PurchaseOrderLine(Id, lineNumber, itemId, quantity, unitCost, vendorItemNumber);
        lines.Add(line);
        return line;
    }
}
