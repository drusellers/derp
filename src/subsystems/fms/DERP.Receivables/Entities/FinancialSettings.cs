using DERP.Data;
using DERP.PaymentTerms;
namespace DERP.Receivables;

public sealed class CustomerFinancialSettings : Entity<Guid>
{
    private CustomerFinancialSettings() { }
    public CustomerFinancialSettings(Guid customerId, Guid termId, decimal creditLimit)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("A counterparty is required.");
        Id = customerId; Change(termId, creditLimit);
    }
    public Guid LedgerId { get; internal set; }
    public Guid DefaultTermId { get; private set; }
    public decimal CreditLimit { get; private set; }
    public void Change(Guid termId, decimal creditLimit)
    {
        if (termId == Guid.Empty || creditLimit < 0 || creditLimit > 99999999999999999.99m || decimal.Round(creditLimit, 2) != creditLimit)
            throw new ArgumentException("A term and nonnegative exact monetary credit limit are required.");
        DefaultTermId = termId; CreditLimit = creditLimit;
    }
}
public sealed class OrderFinancialTerms : Entity<Guid>
{
    private OrderFinancialTerms() { }
    public OrderFinancialTerms(Guid orderId, TermSnapshot terms)
    {
        if (orderId == Guid.Empty) throw new ArgumentException("An order is required.");
        Id = orderId; TermsJson = System.Text.Json.JsonSerializer.Serialize(terms);
    }
    public string TermsJson { get; private set; } = "";
    public TermSnapshot Snapshot() => System.Text.Json.JsonSerializer.Deserialize<TermSnapshot>(TermsJson)!;
}
/// <summary>Assigns an entire posted on-account payment to exactly one order. It is not a second cash posting.</summary>
public sealed class OrderFunding : Entity<Guid>
{
    private OrderFunding() { }
    public OrderFunding(Guid id, Guid orderId, Guid receiptId, string method)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || receiptId == Guid.Empty) throw new ArgumentException("Stable IDs are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        if (method.Length > 50) throw new ArgumentException("Payment method must fit 50 characters.");
        Id = id; OrderId = orderId; ReceiptId = receiptId; Method = method.Trim();
    }
    public Guid OrderId { get; private set; }
    public Guid ReceiptId { get; private set; }
    public string Method { get; private set; } = "";
}
