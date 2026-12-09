using DERP.Data;

namespace DERP.GL;

/// <summary>Financial ownership in this database, not a general organization or tenancy model.</summary>
public sealed class LegalEntity : Entity<Guid>
{
    private LegalEntity() { }
    internal LegalEntity(Guid id, string name) { Id = id; Name = name; }
    public string Name { get; private set; } = "";
    public bool IsActive { get; private set; } = true;
}

public sealed class ChartOfAccounts : Entity<Guid>
{
    private ChartOfAccounts() { }
    internal ChartOfAccounts(Guid id, Guid legalEntityId, string name)
    { Id = id; LegalEntityId = legalEntityId; Name = name; }
    public Guid LegalEntityId { get; private set; }
    public string Name { get; private set; } = "";
}

/// <summary>V1 defines calendar months only; configuration does not create or open a year.</summary>
public sealed class FiscalCalendar : Entity<Guid>
{
    private FiscalCalendar() { }
    internal FiscalCalendar(Guid id, Guid legalEntityId, string name)
    { Id = id; LegalEntityId = legalEntityId; Name = name; }
    public Guid LegalEntityId { get; private set; }
    public string Name { get; private set; } = "";
    public string Kind { get; private set; } = "CalendarMonths";
}

/// <summary>A coherent set of USD accrual books. The first slice exposes primary books only.</summary>
public sealed class Ledger : Entity<Guid>
{
    private Ledger() { }
    internal Ledger(InitializeFinancialBooks request)
    {
        Id = request.LedgerId; LegalEntityId = request.LegalEntityId;
        ChartOfAccountsId = request.ChartOfAccountsId; FiscalCalendarId = request.FiscalCalendarId;
        Name = request.LedgerName; FunctionalCurrency = request.Currency;
        AccountingBasis = request.AccountingBasis; AccountingPolicy = request.AccountingPolicy;
    }
    public Guid LegalEntityId { get; private set; }
    public Guid ChartOfAccountsId { get; private set; }
    public Guid FiscalCalendarId { get; private set; }
    public string Name { get; private set; } = "";
    public string FunctionalCurrency { get; private set; } = "USD";
    public string AccountingBasis { get; private set; } = "Accrual";
    public string AccountingPolicy { get; private set; } = "";
    public bool IsPrimary { get; private set; } = true;
}

/// <summary>Immutable receipt for explicit setup, including actor-bound retry identity.</summary>
public sealed class FinancialBooksOperation : Entity<Guid>
{
    private FinancialBooksOperation() { }
    internal FinancialBooksOperation(Guid id, Guid ledgerId, string request, string actor, DateTimeOffset occurredAt)
    { Id = id; LedgerId = ledgerId; Request = request; Actor = actor; OccurredAt = occurredAt; }
    public Guid LedgerId { get; private set; }
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public DateTimeOffset OccurredAt { get; private set; }
}
