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
        var create = new Command("create", "Create a draft, optionally with all lines atomically from JSON.") { date, description, sourceModule, sourceDocument, file };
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
            var journal = new JournalEntry(Date(draft.Date), draft.Description, draft.SourceModule, draft.SourceDocumentId);
            if (draft.Lines is null) throw new ArgumentException("lines must be an array, not null.");
            foreach (var line in draft.Lines)
            {
                if (line is null || string.IsNullOrWhiteSpace(line.Account))
                    throw new ArgumentException("Every line requires an account number.");
                var account = await AccountAsync(db, line.Account, ct);
                journal.AddPosting(account.Id, line.Debit, line.Credit);
            }
            db.JournalEntries.Add(journal);
            await db.SaveChangesAsync(ct);
            return new(await JournalView(db, journal, ct));
        });
        group.Subcommands.Add(create);

        var addId = new Argument<Guid>("id");
        var accountNumber = Required("--account", "Exact account number.");
        var debit = new Option<string?>("--debit") { Description = "Positive decimal amount, maximum two decimal places." };
        var credit = new Option<string?>("--credit") { Description = "Positive decimal amount, maximum two decimal places." };
        var add = new Command("add-line", "Append a debit or credit line to a draft.") { addId, accountNumber, debit, credit };
        Bind(add, true, async (db, p, ct) =>
        {
            var journal = await JournalAsync(db, p.GetValue(addId), ct);
            var account = await AccountAsync(db, p.GetValue(accountNumber)!, ct);
            journal.AddPosting(account.Id, Amount(p.GetValue(debit)), Amount(p.GetValue(credit)));
            await db.SaveChangesAsync(ct);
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
        var post = new Command("post", "Post a balanced draft once. Posted journals cannot be changed or deleted.") { postId };
        Bind(post, true, async (db, p, ct) =>
        {
            var journal = await JournalAsync(db, p.GetValue(postId), ct);
            journal.Post(DateTimeOffset.UtcNow, p.GetValue(actor) ?? Environment.GetEnvironmentVariable("DERP_ACTOR")!);
            await db.SaveChangesAsync(ct);
            return new(await JournalView(db, journal, ct));
        });
        group.Subcommands.Add(post);
        return group;
    }

    private static async Task<object> JournalView(GlDbContext db, JournalEntry journal, CancellationToken ct)
    {
        var ids = journal.Postings.Select(p => p.AccountId).Distinct().ToArray();
        var accounts = await db.Accounts.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        return new
        {
            journal.Id, journal.AccountingDate, journal.Description, journal.Status,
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
        public required string Date { get; init; }
        public required string Description { get; init; }
        public string? SourceModule { get; init; }
        public string? SourceDocumentId { get; init; }
        public List<LineInput> Lines { get; init; } = [];
    }

    private sealed class LineInput
    {
        public required string Account { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
    }
}
