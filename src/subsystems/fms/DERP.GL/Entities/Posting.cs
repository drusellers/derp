using DERP.Data;

namespace DERP.GL;

/// <summary>A single debit or credit to an account, owned by a journal entry.</summary>
public sealed class Posting : Entity<Guid>
{
    private Posting() { }

    internal Posting(Guid journalEntryId, int lineNumber, Guid accountId, decimal debit, decimal credit, Guid? dimensionSetId = null)
    {
        if (accountId == Guid.Empty)
            throw new ArgumentException("An account is required.", nameof(accountId));
        if (debit < 0 || credit < 0 || (debit > 0) == (credit > 0))
            throw new ArgumentException("A posting must have exactly one positive debit or credit.");
        // Initial ledger: one functional currency with two decimal places.
        const decimal maximum = 99999999999999999.99m;
        if (decimal.Round(debit, 2) != debit || decimal.Round(credit, 2) != credit || debit > maximum || credit > maximum)
            throw new ArgumentException("Amounts must fit numeric(19,2); implicit rounding is not allowed.");
        Id = Guid.NewGuid();
        JournalEntryId = journalEntryId;
        LineNumber = lineNumber;
        AccountId = accountId;
        Debit = debit;
        Credit = credit;
        DimensionSetId = dimensionSetId;
    }

    public Guid? DimensionSetId { get; internal set; }
    public Guid ChartOfAccountsId { get; internal set; }
    public Guid JournalEntryId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid AccountId { get; private set; }
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }
}
