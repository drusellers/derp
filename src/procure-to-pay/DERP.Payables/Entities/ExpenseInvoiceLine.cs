using DERP.Data;

namespace DERP.Payables;

/// <summary>Captured expense coding on a standalone vendor bill; never a goods receipt.</summary>
public sealed class ExpenseInvoiceLine : Entity<Guid>
{
    private ExpenseInvoiceLine() { }
    internal ExpenseInvoiceLine(Guid invoiceId, int number, Guid accountId, string description, decimal amount)
    {
        Rules.Id(invoiceId); Rules.Id(accountId); Rules.Money(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (description.Trim().Length > 200) throw new ArgumentException("Line description must fit 200 characters.");
        Id = Guid.NewGuid(); InvoiceId = invoiceId; LineNumber = number;
        AccountId = accountId; Description = description.Trim(); Amount = amount;
    }
    public Guid InvoiceId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid AccountId { get; private set; }
    public string Description { get; private set; } = "";
    public decimal Amount { get; private set; }
}
