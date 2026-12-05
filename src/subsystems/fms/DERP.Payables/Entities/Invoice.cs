using DERP.Data;

namespace DERP.Payables;

public enum DocumentStatus { Draft, Posted, Cancelled }
public enum InvoiceKind { ReceiptMatched, ExpenseBill }

/// <summary>The posted invoice is the payable; settlement is derived from applications.</summary>
public sealed class Invoice : Entity<Guid>
{
    private readonly List<InvoiceLine> lines = [];
    private readonly List<ExpenseInvoiceLine> expenseLines = [];
    private Invoice() { }

    public Invoice(Guid id, Guid vendorId, string vendorName, Guid purchaseOrderId,
        DateOnly invoiceDate, DateOnly dueDate, string vendorInvoiceNumber)
        : this(id, vendorId, vendorName, (Guid?)purchaseOrderId, invoiceDate, dueDate, vendorInvoiceNumber, InvoiceKind.ReceiptMatched) { }

    private Invoice(Guid id, Guid vendorId, string vendorName, Guid? purchaseOrderId,
        DateOnly invoiceDate, DateOnly dueDate, string vendorInvoiceNumber, InvoiceKind kind)
    {
        Rules.Id(id); Rules.Id(vendorId);
        if (kind == InvoiceKind.ReceiptMatched) Rules.Id(purchaseOrderId ?? Guid.Empty);
        Kind = kind;
        ArgumentException.ThrowIfNullOrWhiteSpace(vendorName);
        if (vendorName.Length > 200 || invoiceDate == default || dueDate < invoiceDate)
            throw new ArgumentException("Supply a vendor name, invoice date and due date on or after the invoice date.");
        ArgumentException.ThrowIfNullOrWhiteSpace(vendorInvoiceNumber);
        if (vendorInvoiceNumber.Trim().Length > 200) throw new ArgumentException("Vendor invoice number must fit 200 characters.");
        VendorInvoiceNumber = vendorInvoiceNumber.Trim();
        Id = id;
        VendorId = vendorId;
        VendorName = vendorName;
        PurchaseOrderId = purchaseOrderId;
        InvoiceDate = invoiceDate;
        DueDate = dueDate;
    }

    public string Number { get; private set; } = string.Empty;
    public string VendorInvoiceNumber { get; private set; } = string.Empty;
    public Guid VendorId { get; private set; }
    public string VendorName { get; private set; } = string.Empty;
    public Guid? PurchaseOrderId { get; private set; }
    public InvoiceKind Kind { get; private set; }
    public static Invoice ExpenseBill(Guid id, Guid vendorId, string vendorName, DateOnly date, DateOnly due, string externalNumber) =>
        new(id, vendorId, vendorName, null, date, due, externalNumber, InvoiceKind.ExpenseBill);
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
    public decimal Total { get; private set; }
    public decimal FreightAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal GoodsAmount => Kind == InvoiceKind.ExpenseBill ? 0 : Total - FreightAmount - TaxAmount;

    public void CaptureCharges(decimal freightAmount, decimal taxAmount)
    {
        if (Status != DocumentStatus.Draft || Kind != InvoiceKind.ReceiptMatched) throw new InvalidOperationException("Only receipt-matched draft invoices may capture charges.");
        Rules.Money(freightAmount, false);
        Rules.Money(taxAmount, false);
        var total = checked(GoodsAmount + freightAmount + taxAmount);
        Rules.Money(total, false);
        FreightAmount = freightAmount;
        TaxAmount = taxAmount;
        Total = total;
    }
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
    public IReadOnlyCollection<ExpenseInvoiceLine> ExpenseLines => expenseLines.AsReadOnly();

    public void AddExpenseLine(Guid accountId, string description, decimal amount)
    {
        if (Status != DocumentStatus.Draft || Kind != InvoiceKind.ExpenseBill)
            throw new InvalidOperationException("Expense lines belong only to draft standalone bills.");
        if (expenseLines.Count >= 100) throw new ArgumentException("A bill supports at most 100 expense lines.");
        var line = new ExpenseInvoiceLine(Id, expenseLines.Count + 1, accountId, description, amount);
        var total = checked(Total + line.Amount);
        Rules.Money(total);
        expenseLines.Add(line);
        Total = total;
    }

    public void AddLine(Guid purchaseReceiptLineId, Guid purchaseOrderLineId, Guid itemId, string description, decimal quantity, decimal unitCost, decimal amount)
    {
        if (Status != DocumentStatus.Draft || Kind != InvoiceKind.ReceiptMatched)
            throw new InvalidOperationException("Receipt lines belong only to receipt-matched draft invoices.");
        if (lines.Any(l => l.PurchaseReceiptLineId == purchaseReceiptLineId))
            throw new InvalidOperationException("A receipt line may appear only once per invoice.");
        var line = new InvoiceLine(Id, lines.Count + 1, purchaseReceiptLineId, purchaseOrderLineId, itemId, description, quantity, unitCost, amount);
        var total = checked(Total + line.Amount);
        Rules.Money(total, false);
        lines.Add(line);
        Total = total;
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
        if (Kind == InvoiceKind.ExpenseBill)
        {
            if (PurchaseOrderId is not null || lines.Count != 0 || expenseLines.Count == 0
                || FreightAmount != 0 || TaxAmount != 0 || expenseLines.Sum(l => l.Amount) != Total)
                throw new InvalidOperationException("Load the complete bill; its expense lines must match its total.");
            return;
        }
        if (PurchaseOrderId is null || expenseLines.Count != 0 || lines.Count == 0 || lines.Sum(l => l.Amount) + FreightAmount + TaxAmount != Total)
            throw new InvalidOperationException("Load the complete invoice; its lines must match the total.");
    }
}

public sealed class InvoiceLine : Entity<Guid>
{
    private InvoiceLine() { }
    internal InvoiceLine(Guid invoiceId, int lineNumber, Guid purchaseReceiptLineId, Guid purchaseOrderLineId, Guid itemId,
        string description, decimal quantity, decimal unitCost, decimal amount)
    {
        Rules.Id(purchaseReceiptLineId); Rules.Id(purchaseOrderLineId); Rules.Id(itemId);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (description.Length > 200 || quantity <= 0 || quantity > 999999999999999.9999m
            || unitCost < 0 || unitCost > 999999999999999.9999m
            || decimal.Round(quantity, 4) != quantity || decimal.Round(unitCost, 4) != unitCost)
            throw new ArgumentException("Description must fit 200 characters; quantity and cost must fit numeric(19,4).");
        // Amount allocates the receipt's retained value, including its final rounding residual.
        Rules.Money(amount, false);
        Id = Guid.NewGuid();
        InvoiceId = invoiceId;
        PurchaseReceiptLineId = purchaseReceiptLineId;
        LineNumber = lineNumber;
        PurchaseOrderLineId = purchaseOrderLineId;
        ItemId = itemId;
        Description = description;
        Quantity = quantity;
        UnitCost = unitCost;
        Amount = amount;
    }
    public Guid InvoiceId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid PurchaseReceiptLineId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitCost { get; private set; }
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
