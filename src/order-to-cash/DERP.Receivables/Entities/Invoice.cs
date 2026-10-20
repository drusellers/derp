using DERP.Data;

namespace DERP.Receivables;

public enum DocumentStatus { Draft, Posted, Cancelled }

/// <summary>The posted invoice is the receivable; settlement is derived from applications.</summary>
public sealed class Invoice : Entity<Guid>
{
    private readonly List<InvoiceLine> lines = [];
    private readonly List<InvoiceTax> taxes = [];
    private Invoice() { }

    public Invoice(Guid id, Guid customerId, string customerName, Guid salesOrderId,
        DateOnly invoiceDate, DateOnly dueDate)
    {
        Rules.Id(id); Rules.Id(customerId); Rules.Id(salesOrderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(customerName);
        if (customerName.Length > 200 || invoiceDate == default || dueDate < invoiceDate)
            throw new ArgumentException("Supply a customer name, invoice date and due date on or after the invoice date.");
        Id = id;
        CustomerId = customerId;
        CustomerName = customerName;
        SalesOrderId = salesOrderId;
        InvoiceDate = invoiceDate;
        DueDate = dueDate;
    }

    public string Number { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public Guid SalesOrderId { get; private set; }
    public DateOnly InvoiceDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string? PaymentTermsJson { get; private set; }
    public bool DueDateOverridden { get; private set; }
    public void CapturePaymentTerms(DERP.PaymentTerms.TermSnapshot terms, bool dueDateOverridden)
    {
        if (Status != DocumentStatus.Draft || PaymentTermsJson is not null)
            throw new InvalidOperationException("Invoice terms can only be captured once on a draft.");
        PaymentTermsJson = System.Text.Json.JsonSerializer.Serialize(terms);
        DueDateOverridden = dueDateOverridden;
    }
    public decimal Subtotal { get; private set; }
    public decimal ShippingAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public Guid? TaxCalculationId { get; private set; }
    public string? ShipToSnapshotJson { get; private set; }
    public string? BillToSnapshotJson { get; private set; }
    public IReadOnlyCollection<InvoiceTax> Taxes => taxes.AsReadOnly();
    public decimal Total { get; private set; }
    public DocumentStatus Status { get; private set; }
    public DateOnly? AccountingDate { get; private set; }
    public Guid? JournalEntryId { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancelledBy { get; private set; }
    public string? CancellationReason { get; private set; }

    public void Cancel(DateTimeOffset at, string actor, string reason)
    {
        if (Status != DocumentStatus.Draft) throw new InvalidOperationException("Only draft invoices can be cancelled.");
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (actor.Length > 200 || reason.Length > 1000 || at == default) throw new ArgumentException("Supply cancellation time, actor and a reason up to 1000 characters.");
        Status = DocumentStatus.Cancelled;
        CancelledAt = at.ToUniversalTime(); CancelledBy = actor; CancellationReason = reason;
    }

    public IReadOnlyCollection<InvoiceLine> Lines => lines.AsReadOnly();

    public void AddLine(Guid salesOrderLineId, Guid itemId, string description, decimal quantity, decimal unitPrice)
    {
        if (Status != DocumentStatus.Draft)
            throw new InvalidOperationException("Posted invoices are immutable.");
        if (lines.Any(l => l.SalesOrderLineId == salesOrderLineId))
            throw new InvalidOperationException("An order line may appear only once per invoice.");
        var line = new InvoiceLine(Id, lines.Count + 1, salesOrderLineId, itemId, description, quantity, unitPrice);
        var total = checked(Total + line.Amount);
        Rules.Money(total, false);
        lines.Add(line);
        Subtotal += line.Amount;
        Total = total;
    }

    public void SetCharges(decimal shipping, Guid? calculationId, string? shipTo, string? billTo, IEnumerable<InvoiceTax> allocations)
    {
        if (Status != DocumentStatus.Draft || taxes.Count != 0) throw new InvalidOperationException("Charges are frozen after preparation.");
        Rules.Money(shipping, false);
        var selected = allocations.ToArray();
        if (selected.Any(t => t.InvoiceId != Id)) throw new ArgumentException("Tax allocations belong to another invoice.");
        taxes.AddRange(selected); ShippingAmount = shipping; TaxAmount = taxes.Sum(t => t.Amount);
        TaxCalculationId = calculationId; ShipToSnapshotJson = shipTo; BillToSnapshotJson = billTo;
        Total = Subtotal + shipping + TaxAmount; Rules.Money(Total, false);
    }

    public void Post(Guid journalEntryId, DateOnly accountingDate, DateTimeOffset postedAt, string postedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new InvalidOperationException("Invoice is already posted.");
        ValidateTotal();
        Rules.Money(Total);
        Rules.Posting(journalEntryId, accountingDate, postedAt, postedBy);
        Status = DocumentStatus.Posted;
        JournalEntryId = journalEntryId;
        AccountingDate = accountingDate;
        PostedAt = postedAt.ToUniversalTime();
        PostedBy = postedBy;
    }

    internal void ValidateTotal()
    {
        if (lines.Count == 0 || lines.Sum(l => l.Amount) != Subtotal || taxes.Sum(t => t.Amount) != TaxAmount || Subtotal + ShippingAmount + TaxAmount != Total)
            throw new InvalidOperationException("Load the complete invoice; its lines must match the total.");
    }
}

public sealed class InvoiceLine : Entity<Guid>
{
    private InvoiceLine() { }
    internal InvoiceLine(Guid invoiceId, int lineNumber, Guid salesOrderLineId, Guid itemId,
        string description, decimal quantity, decimal unitPrice)
    {
        Rules.Id(salesOrderLineId); Rules.Id(itemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (description.Length > 200 || quantity <= 0 || quantity > 999999999999999.9999m
            || unitPrice < 0 || unitPrice > 999999999999999.9999m
            || decimal.Round(quantity, 4) != quantity || decimal.Round(unitPrice, 4) != unitPrice)
            throw new ArgumentException("Description must fit 200 characters; quantity and price must fit numeric(19,4).");
        var amount = decimal.Round(checked(quantity * unitPrice), 2, MidpointRounding.AwayFromZero);
        Rules.Money(amount, false);
        Id = Guid.NewGuid();
        InvoiceId = invoiceId;
        LineNumber = lineNumber;
        SalesOrderLineId = salesOrderLineId;
        ItemId = itemId;
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Amount = amount;
    }
    public Guid InvoiceId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid SalesOrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal Amount { get; private set; }
}

internal static class Rules
{
    internal static void Id(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("A nonempty identity is required.");
    }
    internal static void Money(decimal value, bool positive = true)
    {
        if (value < 0 || positive && value == 0 || value > 99999999999999999.99m || decimal.Round(value, 2) != value)
            throw new ArgumentOutOfRangeException(nameof(value), "Amount must fit numeric(19,2) without rounding and be positive (or explicitly allow zero).");
    }
    internal static void Posting(Guid journalId, DateOnly date, DateTimeOffset at, string actor)
    {
        Id(journalId);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (date == default || at == default || actor.Length > 200)
            throw new ArgumentException("Accounting date, posting timestamp and actor (up to 200 characters) are required.");
    }
}
