namespace DERP.Abstractions;

/// <summary>Authorized current facts for order-local finance UI. Suggestions are not command approval.</summary>
public sealed record OrderFinanceSnapshot(IReadOnlyList<OrderCashRow> Cash, IReadOnlyList<OrderInvoiceRow> Invoices,
    bool MoreCash, bool MoreInvoices);
public sealed record OrderCashRow(Guid Id, string Number, string Status, DateOnly Date, decimal Amount,
    decimal Remaining, Guid? SourceOrderId, Guid? AssignedOrderId, bool CanAssign, bool CanApply, Guid? JournalEntryId, bool AppliedHere);
public sealed record OrderInvoiceLine(int Number, string Description, decimal Quantity, decimal UnitPrice, decimal Amount);
public sealed record OrderInvoiceRow(Guid Id, string Number, string Status, DateOnly Date, DateOnly DueDate,
    decimal Total, decimal Remaining, decimal Shipping, decimal Tax, Guid? JournalEntryId,
    IReadOnlyList<OrderInvoiceLine> Lines);
