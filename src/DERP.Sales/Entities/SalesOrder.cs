using DERP.Data;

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

    public string Number { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyCollection<SalesOrderLine> Lines => lines.AsReadOnly();

    /// <summary>Pass the agreed price explicitly; later item price changes must not reprice this line.</summary>
    public SalesOrderLine AddLine(Guid itemId, decimal quantity, decimal unitPrice)
    {
        var lineNumber = lines.Count == 0 ? 1 : checked(lines.Max(l => l.LineNumber) + 1);
        var line = new SalesOrderLine(Id, lineNumber, itemId, quantity, unitPrice);
        lines.Add(line);
        return line;
    }
}
