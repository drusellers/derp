using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.GL;

public sealed class GlDbContext(DbContextOptions<GlDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "gl";
    protected override string? DefaultSchema => Schema;
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<Posting> Postings => Set<Posting>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var journalChanges = ChangeTracker.Entries<JournalEntry>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        var lineChanges = ChangeTracker.Entries<Posting>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        if (lineChanges.Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Postings are append-only; create a replacement draft instead of editing lines.");
        var ids = journalChanges.Select(e => e.Entity.Id)
            .Concat(lineChanges.Select(e => e.Entity.JournalEntryId)).Distinct().ToArray();

        foreach (var id in ids)
        {
            var stored = await JournalEntries.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, cancellationToken);
            if (stored?.Status == JournalEntryStatus.Posted)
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
            if (journal.Status != JournalEntryStatus.Posted)
                continue;

            journal.ValidateBalance();
            var accountIds = journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
            var activeIds = await Accounts.Where(a => accountIds.Contains(a.Id) && a.IsActive)
                .Select(a => a.Id).ToListAsync(cancellationToken);
            foreach (var account in Accounts.Local.Where(a => accountIds.Contains(a.Id)))
            {
                activeIds.Remove(account.Id);
                if (account.IsActive && Entry(account).State != EntityState.Deleted)
                    activeIds.Add(account.Id);
            }
            if (accountIds.Except(activeIds).Any())
                throw new InvalidOperationException("All postings must reference existing active accounts.");
        }

        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
