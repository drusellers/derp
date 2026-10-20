using DERP.Data;

namespace DERP.Receivables;

/// <summary>Immutable allocation of a retained sales-order tax component, including jurisdiction provenance.</summary>
public sealed class InvoiceTax : Entity<Guid>
{
    private InvoiceTax() { }
    public InvoiceTax(Guid invoiceId, Guid salesOrderTaxId, decimal amount)
    { Rules.Id(invoiceId); Rules.Id(salesOrderTaxId); Rules.Money(amount, false);
      Id = Guid.NewGuid(); InvoiceId = invoiceId; SalesOrderTaxId = salesOrderTaxId; Amount = amount; }
    public Guid InvoiceId { get; private set; }
    public Guid SalesOrderTaxId { get; private set; }
    public decimal Amount { get; private set; }
}
