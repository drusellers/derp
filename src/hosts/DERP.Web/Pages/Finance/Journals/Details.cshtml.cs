using DERP.Abstractions;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Journals;

public sealed record PostingRow(int LineNumber, Guid AccountId, string Number, string Name, decimal Debit, decimal Credit, string Dimensions);
public sealed record PostingAccountChoice(string Number, string Name, AccountType Type);

public sealed class DetailsModel(GlDbContext db, GlJournalOperations operations, JournalMaintenance maintenance, DimensionOperations dimensions) : WritePageModel
{
    public IReadOnlyDictionary<Guid, string> DimensionChoices { get; private set; } = new Dictionary<Guid, string>();
    public JournalEntry Journal { get; private set; } = null!;
    public string DisplayStatus { get; private set; } = "";
    public Guid? ReversalJournalId { get; private set; }
    public IReadOnlyList<JournalOperation> History { get; private set; } = [];
    public Guid AppendCommandId { get; } = Guid.NewGuid();
    public Guid ValidateCommandId { get; } = Guid.NewGuid();
    public Guid PostCommandId { get; } = Guid.NewGuid();
    public Guid CancelCommandId { get; } = Guid.NewGuid();
    public Guid ReverseCommandId { get; } = Guid.NewGuid();
    public Guid NewReversalId { get; } = Guid.NewGuid();
    public IReadOnlyList<PostingRow> Postings { get; private set; } = [];
    public JournalValidation Validation { get; private set; } = null!;
    public IReadOnlyList<PostingAccountChoice> AccountChoices { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct) =>
        await Load(id, ct) ? Page() : NotFound();

    public Task<IActionResult> OnPostAddAsync(Guid id, Guid version, string accountNumber, decimal debit, decimal credit, Guid? commandId, Guid? dimensionSetId, CancellationToken ct) =>
        Change(id, async () =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Enter a valid account number and decimal amounts.");
            await maintenance.Append(new(id, version, accountNumber?.Trim() ?? "", debit, credit, commandId, dimensionSetId), ct);
        }, ct);

    public Task<IActionResult> OnPostPostAsync(Guid id, Guid version, Guid? commandId, CancellationToken ct) =>
        Change(id, async () =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Invalid posting request.");
            await maintenance.Post(new(id, version, commandId), ct);
        }, ct);

    public Task<IActionResult> OnPostValidateAsync(Guid id, Guid version, Guid commandId, CancellationToken ct) =>
        Change(id, async () =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Invalid validation request.");
            await maintenance.Validate(new(commandId, id, version), ct);
        }, ct);

    public Task<IActionResult> OnPostCancelAsync(Guid id, Guid version, Guid commandId, string reason, CancellationToken ct) =>
        Change(id, async () =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Invalid cancellation request.");
            await maintenance.Cancel(new(commandId, id, version, reason), ct);
        }, ct);

    public async Task<IActionResult> OnPostReverseAsync(Guid id, Guid version, Guid commandId, Guid reversalId, DateOnly accountingDate, string reason, CancellationToken ct)
    {
        JournalOperation? receipt = null;
        if (await TryWriteAsync(async () =>
        {
            if (!ModelState.IsValid) throw new ArgumentException("Enter a valid reversal date, command identity and reason.");
            receipt = await maintenance.Reverse(new(commandId, id, version, reversalId, accountingDate, reason), ct);
        })) return RedirectToPage(new { id = receipt!.ResultJournalId });
        await Load(id, ct); return Page();
    }

    private async Task<IActionResult> Change(Guid id, Func<Task> change, CancellationToken ct)
    {
        if (await TryWriteAsync(change)) return RedirectToPage(new { id });
        db.ChangeTracker.Clear();
        await Load(id, ct);
        return Page();
    }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        JournalMaintenance.JournalDetail detail;
        try { detail = await maintenance.Detail(id, ct); }
        catch (KeyNotFoundException) { return false; }
        Journal = detail.Journal; DisplayStatus = detail.DisplayStatus; ReversalJournalId = detail.ReversalJournalId;
        History = await maintenance.History(id, limit: 20, ct: ct);
        var ids = Journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var catalog = await dimensions.List(ct);
        DimensionChoices = catalog.Sets.ToDictionary(s => s.Id, s => s.CanonicalKey == "_" ? "Unclassified" : string.Join(", ", catalog.Members.Where(m => m.DimensionSetId == s.Id).Select(m => catalog.Dimensions.Single(d => d.Id == m.DimensionId).Code + "=" + catalog.Values.Single(v => v.Id == m.ValueId).Code)));
        Postings = Journal.Postings.OrderBy(p => p.LineNumber).Select(p =>
            new PostingRow(p.LineNumber, p.AccountId, accounts[p.AccountId].Number,
                accounts[p.AccountId].Name, p.Debit, p.Credit, p.DimensionSetId is { } set ? DimensionChoices.GetValueOrDefault(set, "Unknown classification") : "Unclassified")).ToArray();
        if (Journal.Status is JournalEntryStatus.Draft or JournalEntryStatus.Validated && Journal.SourceModule is null)
            AccountChoices = await db.Accounts.AsNoTracking().Where(a => a.IsActive)
                .OrderBy(a => a.Number).ThenBy(a => a.Id)
                .Select(a => new PostingAccountChoice(a.Number, a.Name, a.Type)).ToArrayAsync(ct);
        Validation = await operations.ValidateAsync(id, ct);
        return true;
    }
}
