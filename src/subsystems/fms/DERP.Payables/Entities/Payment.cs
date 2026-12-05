using DERP.Data;

namespace DERP.Payables;

public sealed class Payment : Entity<Guid>
{
    private Payment() { }
    public Payment(Guid id, Guid vendorId, DateOnly paymentDate, decimal amount, string reference, Guid? sourceOrderId = null)
    {
        Rules.Id(id); Rules.Id(vendorId); Rules.Money(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (paymentDate == default || reference.Length > 200)
            throw new ArgumentException("Payment date and reference (up to 200 characters) are required.");
        Id = id;
        VendorId = vendorId;
        PaymentDate = paymentDate;
        Amount = amount;
        Reference = reference;
        if (sourceOrderId is { } origin) Rules.Id(origin);
        SourceOrderId = sourceOrderId;
    }
    /// <summary>Creation provenance only; not a funding assignment or settlement.</summary>
    public Guid? SourceOrderId { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public Guid VendorId { get; private set; }
    public DateOnly PaymentDate { get; private set; }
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
            throw new InvalidOperationException("Payment is already posted.");
        Rules.Posting(journalEntryId, accountingDate, postedAt, postedBy);
        Status = DocumentStatus.Posted;
        JournalEntryId = journalEntryId;
        AccountingDate = accountingDate;
        PostedAt = postedAt.ToUniversalTime();
        PostedBy = postedBy;
    }
}

/// <summary>Allocates already-posted cash; it creates no GL journal.</summary>
public sealed class PaymentApplication : Entity<Guid>
{
    private PaymentApplication() { }
    public PaymentApplication(Guid id, Guid invoiceId, Guid paymentId, decimal amount, DateOnly applicationDate)
    {
        Rules.Id(id); Rules.Id(invoiceId); Rules.Id(paymentId); Rules.Money(amount);
        if (applicationDate == default) throw new ArgumentException("An application date is required.");
        Id = id;
        InvoiceId = invoiceId;
        PaymentId = paymentId;
        Amount = amount;
        ApplicationDate = applicationDate;
    }
    public Guid InvoiceId { get; private set; }
    public Guid PaymentId { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly ApplicationDate { get; private set; }
}
