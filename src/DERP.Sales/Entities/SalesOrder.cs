using DERP.Data;
using DERP.Abstractions;

namespace DERP.Sales;

/// <summary>A sales document, not an invoice or a GL posting.</summary>
public sealed class SalesOrder : Entity<Guid>
{
    private readonly List<SalesOrderLine> lines = [];
    private SalesOrder() { }

    public SalesOrder(Guid customerId, DateOnly orderDate)
    {
        if (customerId == Guid.Empty)
            throw new ArgumentException("A customer is required.", nameof(customerId));
        Id = Guid.NewGuid();
        CustomerId = customerId;
        OrderDate = orderDate;
    }

    public OrderStatus Status { get; private set; }
    public string Number { get; private set; } = string.Empty;

    public DecisionEvaluation EvaluateSubmission(bool customerActive, bool permitted) => SubmissionGraph.Evaluate(id => id switch
    {
        "permitted" => permitted,
        "draft" => Status == OrderStatus.Draft,
        "customer_active" => customerActive,
        "has_lines" => lines.Count > 0,
        _ => throw new InvalidOperationException("Unknown submission decision.")
    });

    public DecisionEvaluation Submit(bool customerActive, bool permitted)
    {
        var result = EvaluateSubmission(customerActive, permitted);
        if (result.Outcome == "accepted") Status = OrderStatus.Accepted;
        if (result.Outcome == "rejected") Status = OrderStatus.Rejected;
        return result;
    }

    public void Revise()
    {
        Require(OrderStatus.Rejected);
        Status = OrderStatus.Draft;
    }

    public void Cancel()
    {
        if (Status is not (OrderStatus.Draft or OrderStatus.Rejected or OrderStatus.Accepted))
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
        lines.Single(l => l.Id == lineId).Change(quantity, unitPrice);
    }

    private void Require(OrderStatus status)
    {
        if (Status != status) throw new InvalidOperationException($"Order must be {status}.");
    }

    public static DecisionGraph SubmissionGraph { get; } = new("SubmitOrder", 1, "permitted",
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
    public Guid CustomerId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyCollection<SalesOrderLine> Lines => lines.AsReadOnly();

    /// <summary>Pass the agreed price explicitly; later item price changes must not reprice this line.</summary>
    public SalesOrderLine AddLine(Guid itemId, decimal quantity, decimal unitPrice)
    {
        Require(OrderStatus.Draft);
        var lineNumber = lines.Count == 0 ? 1 : checked(lines.Max(l => l.LineNumber) + 1);
        var line = new SalesOrderLine(Id, lineNumber, itemId, quantity, unitPrice);
        lines.Add(line);
        return line;
    }
}
