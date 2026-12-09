using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed class GlDbContext(DbContextOptions<GlDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "gl";
    protected override string? DefaultSchema => Schema;
    public DbSet<LegalEntity> LegalEntities => Set<LegalEntity>();
    public DbSet<Ledger> Ledgers => Set<Ledger>();
    public DbSet<ChartOfAccounts> ChartsOfAccounts => Set<ChartOfAccounts>();
    public DbSet<FiscalCalendar> FiscalCalendars => Set<FiscalCalendar>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<FinancialBooksOperation> FinancialBooksOperations => Set<FinancialBooksOperation>();
    internal bool FinancialSetupWorkflow { get; init; }
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<Posting> Postings => Set<Posting>();
    public DbSet<LedgerPeriod> AccountingPeriods => Set<LedgerPeriod>();
    public DbSet<PeriodOperation> PeriodOperations => Set<PeriodOperation>();
    public DbSet<LedgerAccountBalance> LedgerAccountBalances => Set<LedgerAccountBalance>();
    public DbSet<FinancialDimension> FinancialDimensions => Set<FinancialDimension>();
    public DbSet<FinancialDimensionValue> FinancialDimensionValues => Set<FinancialDimensionValue>();
    public DbSet<DimensionSet> DimensionSets => Set<DimensionSet>();
    public DbSet<DimensionSetMember> DimensionSetMembers => Set<DimensionSetMember>();
    internal bool DimensionWorkflow { get; init; }
    internal bool PeriodWorkflow { get; init; }
    public DbSet<JournalOperation> JournalOperations => Set<JournalOperation>();
    internal bool JournalWorkflow { get; set; }
    internal HashSet<Guid> AuthorizedAdjustmentPostings { get; } = [];

    private void ValidatePeriodChanges()
    {
        foreach (var definition in ChangeTracker.Entries().Where(e => e.Entity is FiscalYear or FiscalPeriod))
            if (definition.State is not (EntityState.Unchanged or EntityState.Detached)
                && (!PeriodWorkflow || definition.State != EntityState.Added))
                throw new InvalidOperationException("Fiscal definitions are immutable and owned by GlPeriodOperations.");
        var periods = ChangeTracker.Entries<LedgerPeriod>().Where(e => e.State != EntityState.Unchanged && e.State != EntityState.Detached);
        foreach (var entry in periods)
        {
            if (!PeriodWorkflow || entry.State == EntityState.Deleted)
                throw new InvalidOperationException("Maintain accounting periods through GlPeriodOperations; periods cannot be deleted.");
            if (entry.State == EntityState.Modified && entry.Properties.Any(p => p.IsModified
                && p.Metadata.Name is not (nameof(LedgerPeriod.Status) or nameof(LedgerPeriod.Version)
                    or nameof(LedgerPeriod.ModifiedAt) or nameof(LedgerPeriod.ModifiedBy))))
                throw new InvalidOperationException("Accounting period identities and calendar dates are immutable.");
        }
        foreach (var entry in ChangeTracker.Entries<PeriodOperation>().Where(e => e.State != EntityState.Unchanged && e.State != EntityState.Detached))
            if (!PeriodWorkflow || entry.State != EntityState.Added)
                throw new InvalidOperationException("Accounting period history is append-only and owned by GlPeriodOperations.");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var posting = ChangeTracker.Entries<JournalEntry>().Any(e => e.State is EntityState.Added or EntityState.Modified
            && e.Entity.Status == JournalEntryStatus.Posted);
        if (!posting || Database.CurrentTransaction is not null)
            return await SaveCore(acceptAllChangesOnSuccess, cancellationToken);

        // Enter EF's strategy scope for explicit transactions, but never replay tracked state.
        // Coordinators already own a transaction and retry their whole operation with fresh contexts.
        var attempted = false;
        return await Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            if (attempted) throw new InvalidOperationException("Posting transaction failed. Discard this unit of work and reload before retrying.");
            attempted = true;
            await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
            var result = await SaveCore(false, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            if (acceptAllChangesOnSuccess) ChangeTracker.AcceptAllChanges();
            return result;
        });
    }

    private async Task<int> SaveCore(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken)
    {
        ChangeTracker.DetectChanges();
        ValidatePeriodChanges();
        if (ChangeTracker.Entries().Any(e => e.Entity is LedgerAccountBalance or JournalBalanceEffect or BalanceRebuildReceipt && e.State is not (EntityState.Unchanged or EntityState.Detached)))
            throw new InvalidOperationException("Balance projections are trigger/rebuild-owned, never edited through EF.");
        foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is FinancialDimension or FinancialDimensionValue or DimensionSet or DimensionSetMember))
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
            if (!DimensionWorkflow || entry.State == EntityState.Deleted || entry.Entity is DimensionSet or DimensionSetMember && entry.State != EntityState.Added)
                throw new InvalidOperationException("Dimension definitions and canonical sets are retained and owner-maintained.");
            if (entry.State == EntityState.Modified && entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("IsActive" or "Version" or "ModifiedAt" or "ModifiedBy")))
                throw new InvalidOperationException("Classification identity and labels are retained; only activation may change.");
        }
        if (ChangeTracker.Entries<FinancialIdentityFence>().Any(e => e.State is not (EntityState.Unchanged or EntityState.Detached)))
            throw new InvalidOperationException("Financial identity coordination state is deployment/trigger-owned, not an editable financial record.");
        foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is LegalEntity or Ledger or ChartOfAccounts or FiscalCalendar or FinancialBooksOperation))
            if (entry.State is not (EntityState.Unchanged or EntityState.Detached)
                && (!FinancialSetupWorkflow || entry.State != EntityState.Added))
                throw new InvalidOperationException("Financial book definitions are retained and maintained through FinancialBooksOperations.");
        foreach (var receipt in ChangeTracker.Entries<JournalOperation>())
            if (receipt.State is not (EntityState.Unchanged or EntityState.Detached) && (!JournalWorkflow || receipt.State != EntityState.Added))
                throw new InvalidOperationException("Journal command history is append-only and command-owned.");
        var journalChanges = ChangeTracker.Entries<JournalEntry>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        var lineChanges = ChangeTracker.Entries<Posting>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        if (lineChanges.Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Postings are append-only; create a replacement draft instead of editing lines.");
        var ids = journalChanges.Select(e => e.Entity.Id)
            .Concat(lineChanges.Select(e => e.Entity.JournalEntryId)).Distinct().ToArray();

        var newAccounts = ChangeTracker.Entries<Account>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
        Ledger? ledger = null;
        if (newAccounts.Length > 0 || ids.Length > 0)
        {
            ledger = await FinancialContextResolver.Ledger(this, null, cancellationToken);
            if (journalChanges.Any(e => e.Entity.Status == JournalEntryStatus.Posted))
                await Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({ledger.Id.ToString()}, 7355))", cancellationToken);
            foreach (var account in newAccounts)
            {
                if (account.ChartOfAccountsId == Guid.Empty) account.ChartOfAccountsId = ledger.ChartOfAccountsId;
                if (account.ChartOfAccountsId != ledger.ChartOfAccountsId)
                    throw new InvalidOperationException("An account must belong to the configured ledger's chart.");
            }
        }
        foreach (var account in ChangeTracker.Entries<Account>().Where(e => e.State == EntityState.Modified))
            if (account.Property(a => a.ChartOfAccountsId).IsModified)
                throw new InvalidOperationException("An account's chart ownership cannot change.");

        var postingJournals = new List<JournalEntry>();
        foreach (var id in ids)
        {
            var stored = await JournalEntries.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, cancellationToken);
            if (stored?.Status is JournalEntryStatus.Posted or JournalEntryStatus.Cancelled)
                throw new InvalidOperationException("Posted journal entries and their postings are immutable.");

            var journal = JournalEntries.Local.SingleOrDefault(j => j.Id == id)
                ?? await JournalEntries.SingleAsync(j => j.Id == id, cancellationToken);
            if (stored is not null && Entry(journal).State != EntityState.Added
                && Entry(journal).Property(j => j.Version).OriginalValue != stored.Version)
                throw new DbUpdateConcurrencyException("The journal entry changed; reload it before saving.");
            if (Entry(journal).State != EntityState.Added
                && Entry(journal).Property(j => j.Status).OriginalValue == JournalEntryStatus.Posted)
                throw new InvalidOperationException("Posted journal entries and their postings are immutable.");
            if (Entry(journal).State == EntityState.Deleted)
                throw new InvalidOperationException("Journal entries are retained for audit; deletion is not supported.");

            // Every child change also updates the aggregate's concurrency token. A stale
            // editor cannot append lines after another context has posted the journal.
            if (Entry(journal).State != EntityState.Added)
            {
                await Entry(journal).Collection(j => j.Postings).LoadAsync(cancellationToken);
                journal.Version = Guid.NewGuid();
                Entry(journal).Property(j => j.Version).IsModified = true;
            }
            if (Entry(journal).State == EntityState.Added)
            {
                if (journal.LedgerId == Guid.Empty) journal.LedgerId = ledger!.Id;
                if (journal.LedgerId != ledger!.Id) throw new InvalidOperationException("Journal ledger ownership does not match the configured books.");
                journal.ChartOfAccountsId = ledger.ChartOfAccountsId;
                foreach (var line in journal.Postings) line.ChartOfAccountsId = ledger.ChartOfAccountsId;
            }
            else if (journal.LedgerId != ledger!.Id || journal.ChartOfAccountsId != ledger.ChartOfAccountsId)
                throw new InvalidOperationException("Journal ownership cannot change.");
            await DimensionOperations.EnsureEmpty(this, journal, cancellationToken);
            foreach (var line in journal.Postings)
            {
                if (Entry(line).State == EntityState.Added) line.ChartOfAccountsId = journal.ChartOfAccountsId;
                if (line.ChartOfAccountsId != journal.ChartOfAccountsId)
                    throw new InvalidOperationException("Posting chart ownership does not match its journal.");
            }
            if (stored is not null && stored.PostingIntent != journal.PostingIntent)
                throw new InvalidOperationException("Journal posting intent is immutable.");
            if (journal.Status != JournalEntryStatus.Posted)
                continue;

            if (journal.PostingIntent == JournalPostingIntent.Adjustment && !AuthorizedAdjustmentPostings.Contains(journal.Id))
                throw new UnauthorizedAccessException("Adjustment posting requires the authorized GL posting boundary.");
            postingJournals.Add(journal);
            journal.ValidateBalance();
            if (journal.ReversesJournalId is { } originalId)
            {
                var original = await JournalEntries.AsNoTracking().Include(j => j.Postings).SingleAsync(j => j.Id == originalId, cancellationToken);
                if (original.Status != JournalEntryStatus.Posted || original.ReversesJournalId is not null || original.LedgerId != journal.LedgerId
                    || original.SourceModule != journal.SourceModule || original.SourceDocumentId != journal.SourceDocumentId
                    || journal.SourceEffect != $"reversal:{originalId:D}"
                    || original.Postings.Count != journal.Postings.Count
                    || original.Postings.OrderBy(p => p.LineNumber).Zip(journal.Postings.OrderBy(p => p.LineNumber)).Any(pair =>
                        pair.First.DimensionSetId != pair.Second.DimensionSetId || pair.First.LineNumber != pair.Second.LineNumber || pair.First.AccountId != pair.Second.AccountId || pair.First.Debit != pair.Second.Credit || pair.First.Credit != pair.Second.Debit))
                    throw new InvalidOperationException("A reversal must exactly compensate an original posted journal in the same ledger.");
            }
            else if (journal.SourceEffect.StartsWith("reversal:", StringComparison.Ordinal))
                throw new InvalidOperationException("Reversal effect identities require an exact original-journal link.");
            var accountIds = journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
            var lockedAccounts = await Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE id = ANY({accountIds}) ORDER BY id FOR SHARE")
                .AsNoTracking().ToListAsync(cancellationToken);
            var activeIds = lockedAccounts.Where(a => a.ChartOfAccountsId == journal.ChartOfAccountsId && (a.IsActive || journal.ReversesJournalId is not null)).Select(a => a.Id).ToList();
            foreach (var account in Accounts.Local.Where(a => accountIds.Contains(a.Id) && Entry(a).State is EntityState.Added or EntityState.Modified))
            {
                activeIds.Remove(account.Id);
                if (account.ChartOfAccountsId == journal.ChartOfAccountsId && (account.IsActive || journal.ReversesJournalId is not null) && Entry(account).State != EntityState.Deleted)
                    activeIds.Add(account.Id);
            }
            if (accountIds.Except(activeIds).Any())
                throw new InvalidOperationException("All postings must reference existing active accounts.");
            await DimensionOperations.Validate(this, journal, cancellationToken);
        }

        await GlPeriodEligibility.LockAndValidate(this, postingJournals, cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
