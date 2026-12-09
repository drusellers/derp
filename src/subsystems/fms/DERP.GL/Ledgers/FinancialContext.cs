using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

/// <summary>Resolved owner identities; passing a context never grants access to its resources.</summary>
public sealed record FinancialContext(Guid LegalEntityId, Guid LedgerId, Guid ChartOfAccountsId,
    Guid FiscalCalendarId, string Currency);

internal static class FinancialContextResolver
{
    internal static async Task<Ledger> Ledger(GlDbContext db, Guid? requestedId, CancellationToken ct)
    {
        var ledger = await db.Ledgers.AsNoTracking().SingleOrDefaultAsync(l => l.IsPrimary, ct)
            ?? throw new InvalidOperationException("Financial books are not configured. Initialize the legal entity and primary ledger in Finance → Financial books or 'gl ledger initialize'.");
        if (requestedId is { } id && id != ledger.Id)
            throw new ArgumentException("The requested ledger is not this database's primary ledger.");
        if (!await db.LegalEntities.AnyAsync(e => e.Id == ledger.LegalEntityId && e.IsActive, ct))
            throw new InvalidOperationException("The ledger's legal entity is inactive.");
        return ledger;
    }
}
