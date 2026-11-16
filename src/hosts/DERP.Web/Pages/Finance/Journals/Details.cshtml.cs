using DERP.Abstractions;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Journals;

public sealed record PostingRow(int LineNumber, Guid AccountId, string Number, string Name, decimal Debit, decimal Credit);
public sealed record PostingAccountChoice(string Number, string Name, AccountType Type);

public sealed class DetailsModel(GlDbContext db, GlJournalOperations operations, TimeProvider clock, ICurrentActor actor) : WritePageModel
{
    public JournalEntry Journal { get; private set; } = null!;
    public IReadOnlyList<PostingRow> Postings { get; private set; } = [];
    public JournalValidation Validation { get; private set; } = null!;
    public IReadOnlyList<PostingAccountChoice> AccountChoices { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct) =>
        await Load(id, ct) ? Page() : NotFound();

    public Task<IActionResult> OnPostAddAsync(Guid id, Guid version, string accountNumber, decimal debit, decimal credit, CancellationToken ct) =>
        Change(id, version, async journal =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Enter a valid account number and decimal amounts.");
            var number = accountNumber?.Trim();
            var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Number == number, ct)
                ?? throw new ArgumentException("Account number was not found.");
            if (!account.IsActive) throw new ArgumentException("Select an active account.");
            journal.AddPosting(account.Id, debit, credit);
        }, ct);

    public Task<IActionResult> OnPostPostAsync(Guid id, Guid version, CancellationToken ct) =>
        Change(id, version, journal =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Invalid posting request.");
            journal.Post(clock.GetUtcNow(), actor.ActorId);
            return Task.CompletedTask;
        }, ct);

    private async Task<IActionResult> Change(Guid id, Guid version, Func<JournalEntry, Task> change, CancellationToken ct)
    {
        var journal = await db.JournalEntries.Include(j => j.Postings).SingleOrDefaultAsync(j => j.Id == id, ct);
        if (journal is null) return NotFound();
        var saved = await TryWriteAsync(async () =>
        {
            CheckVersion(journal.Version, version);
            // Process documents must be posted through their owning coordinator, never this editor.
            if (journal.SourceModule is not null) throw new ArgumentException("Source journals are managed by their business process.");
            await change(journal);
            await db.SaveChangesAsync(ct);
        });
        if (saved) return RedirectToPage(new { id });
        db.ChangeTracker.Clear();
        await Load(id, ct);
        return Page();
    }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Journal = (await db.JournalEntries.AsNoTracking().Include(j => j.Postings)
            .SingleOrDefaultAsync(j => j.Id == id, ct))!;
        if (Journal is null) return false;
        var ids = Journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        Postings = Journal.Postings.OrderBy(p => p.LineNumber).Select(p =>
            new PostingRow(p.LineNumber, p.AccountId, accounts[p.AccountId].Number,
                accounts[p.AccountId].Name, p.Debit, p.Credit)).ToArray();
        if (Journal.Status == JournalEntryStatus.Draft && Journal.SourceModule is null)
            AccountChoices = await db.Accounts.AsNoTracking().Where(a => a.IsActive)
                .OrderBy(a => a.Number).ThenBy(a => a.Id)
                .Select(a => new PostingAccountChoice(a.Number, a.Name, a.Type)).ToArrayAsync(ct);
        Validation = await operations.ValidateAsync(id, ct);
        return true;
    }
}
