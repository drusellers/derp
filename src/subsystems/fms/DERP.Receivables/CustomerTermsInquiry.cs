using DERP.Abstractions;
using DERP.PaymentTerms;
using Microsoft.EntityFrameworkCore;

namespace DERP.Receivables;

public sealed record CustomerTermsSummary(string TermCode, string TermDescription, PaymentTermKind Kind,
    int Days, decimal CreditLimit, bool HasCustomerSettings);

/// <summary>Authorized selected customer defaults, not a payment-term catalog or a credit-availability check.</summary>
public sealed class CustomerTermsInquiry(ReceivablesDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<CustomerTermsSummary> Get(Guid customerId, CancellationToken ct = default)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("A customer is required.", nameof(customerId));
        ct.ThrowIfCancellationRequested();
        if (!await authorizer.IsAllowed("ReadCustomerFinancialSettings", customerId, ct))
            throw new UnauthorizedAccessException("Customer financial settings access denied.");
        // The caller resolves the customer. Read the selected term and limit together, without inserting defaults.
        // Missing settings use the same PREPAY / zero policy as SalesAccounting's new-order workflow.
        var summary = await (
            from term in db.Set<PaymentTerm>().AsNoTracking()
            from settings in db.FinancialSettings.AsNoTracking().Where(s => s.Id == customerId)
                .Select(s => new { Id = (Guid?)s.Id, TermId = (Guid?)s.DefaultTermId, Limit = (decimal?)s.CreditLimit }).DefaultIfEmpty()
            where term.Id == (settings.TermId ?? PaymentTerm.PrepayId)
            select new CustomerTermsSummary(term.Code, term.Description, term.Kind, term.Days,
                settings.Limit ?? 0, settings.Id.HasValue)
        ).SingleOrDefaultAsync(ct);
        return summary ?? throw new InvalidOperationException("The customer's default payment term is unavailable.");
    }
}
