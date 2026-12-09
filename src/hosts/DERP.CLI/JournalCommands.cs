using System.CommandLine;
using System.Text.Json;
using DERP.GL;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Journals()
    {
        var group = new Command("journal", "Append-only drafts, validation and immutable posting.");
        var status = new Option<JournalEntryStatus?>("--status");
        var from = new Option<string?>("--from") { Description = "Inclusive accounting date (yyyy-MM-dd)." };
        var to = new Option<string?>("--to") { Description = "Inclusive accounting date (yyyy-MM-dd)." };
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var list = new Command("list", "List journals in stable accounting-date/ID order; default page size 100.") { status, from, to, limit, offset };
        Bind(list, false, async (db, p, ct) =>
        {
            if (p.GetValue(limit) is < 1 or > 1000 || p.GetValue(offset) < 0)
                throw new ArgumentException("--limit must be 1–1000 and --offset must be nonnegative.");
            var start = p.GetValue(from) is { } f ? Date(f) : (DateOnly?)null;
            var end = p.GetValue(to) is { } t ? Date(t) : (DateOnly?)null;
            if (start > end) throw new ArgumentException("--from must not be after --to.");
            var query = db.JournalEntries.AsNoTracking().AsQueryable();
            if (p.GetValue(status) is { } state) query = query.Where(j => j.Status == state);
            if (start is not null) query = query.Where(j => j.AccountingDate >= start);
            if (end is not null) query = query.Where(j => j.AccountingDate <= end);
            return new(await query.OrderBy(j => j.AccountingDate).ThenBy(j => j.Id)
                .Skip(p.GetValue(offset)).Take(p.GetValue(limit)).Select(j => new
                {
                    j.Id, j.AccountingDate, j.Description, j.Status, j.SourceModule, j.SourceDocumentId,
                    IsReversed = db.JournalEntries.Any(r => r.ReversesJournalId == j.Id),
                    Debit = j.Postings.Sum(line => line.Debit), Credit = j.Postings.Sum(line => line.Credit)
                }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);

        var showId = new Argument<Guid>("id");
        var show = new Command("show", "Show lines, totals, difference, source and audit metadata.") { showId };
        Bind(show, false, async (db, p, ct) => new(await JournalView(db, await JournalAsync(db, p.GetValue(showId), ct), ct)));
        group.Subcommands.Add(show);

        var date = new Option<string?>("--date") { Description = "Accounting date (yyyy-MM-dd); required without --file." };
        var description = new Option<string?>("--description");
        var sourceModule = new Option<string?>("--source-module");
        var sourceDocument = new Option<string?>("--source-document-id");
        var file = new Option<string?>("--file") { Description = "Create one entire draft from strict JSON; '-' reads stdin. Cannot combine with header flags." };
        var intent = new Option<JournalPostingIntent>("--intent") { Description = "Standard or Adjustment; Adjustment requires separate posting authorization." };
        var create = new Command("create", "Create a draft, optionally with all lines atomically from JSON.") { date, description, sourceModule, sourceDocument, file, intent };
        Bind(create, true, async (db, p, ct) =>
        {
            DraftInput draft;
            if (p.GetValue(file) is { } path)
            {
                if (p.GetValue(date) is not null || p.GetValue(description) is not null
                    || p.GetValue(sourceModule) is not null || p.GetValue(sourceDocument) is not null)
                    throw new ArgumentException("--file cannot be combined with header flags.");
                var content = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
                draft = JsonSerializer.Deserialize<DraftInput>(content, CliOutput.JsonOptions)
                    ?? throw new ArgumentException("A draft JSON object is required.");
            }
            else
            {
                draft = new DraftInput
                {
                    Date = p.GetValue(date) ?? throw new ArgumentException("--date is required without --file."),
                    Description = p.GetValue(description) ?? throw new ArgumentException("--description is required without --file."),
                    SourceModule = p.GetValue(sourceModule), SourceDocumentId = p.GetValue(sourceDocument)
                };
            }
            if (draft.Lines is null) throw new ArgumentException("lines must be an array, not null.");
            if (!Enum.IsDefined(p.GetValue(intent))) throw new ArgumentException("Choose Standard or Adjustment intent.");
            var request = new CreateJournalDraft(draft.Id ?? Guid.NewGuid(), Date(draft.Date), draft.Description,
                draft.SourceModule, draft.SourceDocumentId, draft.Lines.Select(line => line is null
                    ? throw new ArgumentException("Every line requires an account number.")
                    : new JournalDraftLine(line.Account, line.Debit, line.Credit, line.DimensionSetId)).ToArray(), draft.LedgerId, draft.OccurrenceDate);
            var service = JournalMaintenanceForCli(db, p);
            var journal = p.GetValue(intent) == JournalPostingIntent.Adjustment
                ? await service.CreateAdjustment(request, ct) : await service.Create(request, ct);
            return new(await JournalView(db, journal, ct));
        });
        group.Subcommands.Add(create);

        var addId = new Argument<Guid>("id");
        var accountNumber = Required("--account", "Exact account number.");
        var debit = new Option<string?>("--debit") { Description = "Positive decimal amount, maximum two decimal places." };
        var credit = new Option<string?>("--credit") { Description = "Positive decimal amount, maximum two decimal places." };
        var dimensionSet = new Option<Guid?>("--dimension-set");
        var appendCommand = new Option<Guid?>("--command-id");
        var appendVersion = new Option<Guid?>("--version");
        var add = new Command("add-line", "Append a debit or credit line; invalidates prior validation.") { addId, accountNumber, debit, credit, appendCommand, appendVersion, dimensionSet };
        Bind(add, true, async (db, p, ct) =>
        {
            var journal = await JournalMaintenanceForCli(db, p).Append(new(p.GetValue(addId), p.GetValue(appendVersion),
                p.GetValue(accountNumber)!, Amount(p.GetValue(debit)), Amount(p.GetValue(credit)), p.GetValue(appendCommand), p.GetValue(dimensionSet)), ct);
            return new(await JournalView(db, journal, ct));
        });
        group.Subcommands.Add(add);

        var validateId = new Argument<Guid>("id");
        var validate = new Command("validate", "Read-only posting preview. Returns exit code 2 when blocked; posting rechecks all rules.") { validateId };
        Bind(validate, false, async (db, p, ct) =>
        {
            var result = await new GlJournalOperations(db).ValidateAsync(p.GetValue(validateId), ct);
            return new(result, result.CanPost ? 0 : 2);
        });
        group.Subcommands.Add(validate);

        var postId = new Argument<Guid>("id");
        var postCommand = new Option<Guid?>("--command-id");
        var postVersion = new Option<Guid?>("--version");
        var post = new Command("post", "Post an editable journal once. Use a stable command ID to replay safely.") { postId, postCommand, postVersion };
        Bind(post, true, async (db, p, ct) =>
        {
            var journal = await JournalMaintenanceForCli(db, p).Post(new(p.GetValue(postId), p.GetValue(postVersion), p.GetValue(postCommand)), ct);
            return new(await JournalView(db, journal, ct));
        });
        group.Subcommands.Add(post);
        GovernedJournals(group);
        return group;
    }

    private static async Task<object> JournalView(GlDbContext db, JournalEntry journal, CancellationToken ct)
    {
        var ids = journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var reversalId = await db.JournalEntries.AsNoTracking().Where(j => j.ReversesJournalId == journal.Id).Select(j => (Guid?)j.Id).SingleOrDefaultAsync(ct);
        return new
        {
            journal.Id, journal.AccountingDate, journal.OccurrenceDate, journal.RecordedAt, journal.Description, journal.Status,
            DisplayStatus = reversalId is null ? journal.Status.ToString() : "Reversed", ReversalJournalId = reversalId,
            journal.ReversesJournalId, journal.SourceEffect, journal.ValidatedAt, journal.ValidatedBy,
            journal.SourceModule, journal.SourceDocumentId, journal.PostedAt, journal.PostedBy,
            journal.CreatedAt, journal.CreatedBy, journal.ModifiedAt, journal.ModifiedBy, journal.Version,
            Debit = journal.Postings.Sum(p => p.Debit), Credit = journal.Postings.Sum(p => p.Credit),
            Difference = journal.Postings.Sum(p => p.Debit - p.Credit),
            Lines = journal.Postings.OrderBy(p => p.LineNumber).Select(p => new
            {
                p.LineNumber, p.AccountId, Account = accounts[p.AccountId].Number,
                Name = accounts[p.AccountId].Name, p.Debit, p.Credit
            }).ToArray()
        };
    }

    private sealed class DraftInput
    {
        public Guid? Id { get; init; }
        public DateOnly? OccurrenceDate { get; init; }
        public required string Date { get; init; }
        public required string Description { get; init; }
        public Guid? LedgerId { get; init; }
        public string? SourceModule { get; init; }
        public string? SourceDocumentId { get; init; }
        public List<LineInput> Lines { get; init; } = [];
    }

    private sealed class LineInput
    {
        public Guid? DimensionSetId { get; init; }
        public required string Account { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
    }
}
