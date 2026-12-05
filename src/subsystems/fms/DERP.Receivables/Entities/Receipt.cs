using DERP.Data;

namespace DERP.Receivables;

public sealed class Receipt : Entity<Guid>
{
    private Receipt() { }
    public Receipt(Guid id, Guid customerId, DateOnly receiptDate, decimal amount, string reference, Guid? sourceOrderId = null)
    {
        Rules.Id(id); Rules.Id(customerId); Rules.Money(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (receiptDate == default || reference.Length > 200)
            throw new ArgumentException("Receipt date and reference (up to 200 characters) are required.");
        Id = id;
        CustomerId = customerId;
        ReceiptDate = receiptDate;
        Amount = amount;
        Reference = reference;
        if (sourceOrderId is { } origin) Rules.Id(origin);
        SourceOrderId = sourceOrderId;
    }
    /// <summary>Creation provenance only; not a funding assignment or settlement.</summary>
    public Guid? SourceOrderId { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public Guid CustomerId { get; private set; }
    public DateOnly ReceiptDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public DocumentStatus Status { get; private set; }
    public DateOnly? AccountingDate { get; private set; }
    public Guid? JournalEntryId { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public string? PostedBy { get; private set; }

    public void Post(Guid journalEntryId, DateOnly accountingDate, DateTimeOffset postedAt, string postedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new InvalidOperationException("Receipt is already posted.");
        Rules.Posting(journalEntryId, accountingDate, postedAt, postedBy);
        Status = DocumentStatus.Posted;
        JournalEntryId = journalEntryId;
        AccountingDate = accountingDate;
        PostedAt = postedAt.ToUniversalTime();
        PostedBy = postedBy;
    }
}

/// <summary>Allocates already-posted cash; it creates no GL journal.</summary>
public sealed class ReceiptApplication : Entity<Guid>
{
    private ReceiptApplication() { }
    public ReceiptApplication(Guid id, Guid invoiceId, Guid receiptId, decimal amount, DateOnly applicationDate)
    {
        Rules.Id(id); Rules.Id(invoiceId); Rules.Id(receiptId); Rules.Money(amount);
        if (applicationDate == default) throw new ArgumentException("An application date is required.");
        Id = id;
        InvoiceId = invoiceId;
        ReceiptId = receiptId;
        Amount = amount;
        ApplicationDate = applicationDate;
    }
    public Guid InvoiceId { get; private set; }
    public Guid ReceiptId { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly ApplicationDate { get; private set; }
}
