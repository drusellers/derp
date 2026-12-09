using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace DERP.GL;

public sealed record JournalDraftLine(string Account, decimal Debit, decimal Credit, Guid? DimensionSetId = null);
public sealed record CreateJournalDraft(Guid Id, DateOnly Date, string Description, string? SourceModule = null,
    string? SourceDocumentId = null, IReadOnlyList<JournalDraftLine>? Lines = null, Guid? LedgerId = null, DateOnly? OccurrenceDate = null);
public sealed record AppendJournalLine(Guid Id, Guid? ExpectedVersion, string Account, decimal Debit, decimal Credit, Guid? CommandId = null, Guid? DimensionSetId = null);
public sealed record PostJournal(Guid Id, Guid? ExpectedVersion = null, Guid? CommandId = null);
public sealed record ValidateJournal(Guid CommandId, Guid Id, Guid ExpectedVersion);
public sealed record CancelJournal(Guid CommandId, Guid Id, Guid ExpectedVersion, string Reason);
public sealed record ReverseJournal(Guid CommandId, Guid Id, Guid ExpectedVersion, Guid ReversalJournalId, DateOnly AccountingDate, string Reason);

/// <summary>Manual commands use fresh units of work; an explicit caller transaction is enlisted, never committed here.</summary>
public sealed class JournalMaintenance(GlDbContext context, IOperationAuthorizer authorizer, ICurrentActor actor,
    TimeProvider clock, IEventPublisherFactory? eventPublishers = null, NpgsqlDataSource? dataSource = null)
{
    public sealed record JournalDetail(JournalEntry Journal, Guid? ReversalJournalId)
    {
        public string DisplayStatus => ReversalJournalId is not null ? "Reversed" : Journal.Status.ToString();
    }
    private sealed record Execution(JournalEntry Result, JournalOperation Receipt);

    public async Task<JournalDetail> Detail(Guid id, CancellationToken ct = default)
    {
        await Require("ReadJournal", id, ct);
        return await Run(async db =>
        {
            await Require("ReadJournal", id, ct);
            var journal = await db.JournalEntries.AsNoTracking().Include(j => j.Postings).SingleOrDefaultAsync(j => j.Id == id, ct)
                ?? throw new KeyNotFoundException("Journal was not found.");
            await AuthorizeLedgerRead(db, journal.LedgerId, ct);
            var reversal = await db.JournalEntries.AsNoTracking().Where(j => j.ReversesJournalId == id).Select(j => (Guid?)j.Id).SingleOrDefaultAsync(ct);
            return new JournalDetail(journal, reversal);
        }, ct);
    }
    private GlPosting Posting => new(authorizer, actor, clock, eventPublishers);

    public Task<JournalEntry> Create(CreateJournalDraft request, CancellationToken ct = default) => CreateCore(request, false, ct);
    public Task<JournalEntry> CreateAdjustment(CreateJournalDraft request, CancellationToken ct = default) => CreateCore(request, true, ct);

    private async Task<JournalEntry> CreateCore(CreateJournalDraft request, bool adjustment, CancellationToken ct)
    {
        if (request.SourceModule is not null || request.SourceDocumentId is not null)
            throw new ArgumentException("Source journals are managed by their business process.");
        var execution = await Execute(request.Id, request.Id, adjustment ? "CreateAdjustment" : "Create", null, request,
            adjustment ? "Create adjustment journal" : "Create manual journal", async (db, existing) =>
        {
            if (existing is not null) throw new InvalidOperationException("This journal ID belongs to another request.");
            var ledger = await FinancialContextResolver.Ledger(db, request.LedgerId, ct);
            await Require("PostToLedger", ledger.Id, ct);
            if (adjustment) await Require("PostAdjustments", ledger.Id, ct);
            var journal = new JournalEntry(request.Date, request.Description, ledgerId: ledger.Id, occurrenceDate: request.OccurrenceDate) { Id = request.Id };
            if (adjustment) journal.MarkAdjustment();
            foreach (var line in request.Lines ?? [])
            {
                if (line is null || string.IsNullOrWhiteSpace(line.Account)) throw new ArgumentException("Every line requires an account number.");
                journal.AddPosting((await Account(db, line.Account, ct)).Id, line.Debit, line.Credit, line.DimensionSetId);
            }
            db.Add(journal); await db.SaveChangesAsync(ct); return journal;
        }, ct);
        return execution.Result;
    }

    public async Task<JournalEntry> Append(AppendJournalLine request, CancellationToken ct = default)
    {
        // Legacy adapters may omit the UUID; it is generated once per invocation, not once per retry.
        // Callers needing replay across invocations supply CommandId explicitly.
        request = request with { CommandId = request.CommandId ?? Guid.NewGuid(), Account = request.Account?.Trim() ?? "" };
        return (await Execute(request.CommandId.Value, request.Id, "Append", request.ExpectedVersion, request, "Added posting line", async (db, journal) =>
        {
            journal!.AddPosting((await Account(db, request.Account, ct)).Id, request.Debit, request.Credit, request.DimensionSetId);
            await db.SaveChangesAsync(ct); return journal;
        }, ct)).Result;
    }

    public async Task<JournalEntry> Post(PostJournal request, CancellationToken ct = default)
    {
        request = request with { CommandId = request.CommandId ?? Guid.NewGuid() };
        return (await Execute(request.CommandId.Value, request.Id, "Post", request.ExpectedVersion, request, "Post manual journal",
            (db, journal) => Posting.PostInTransaction(db, journal!, ct), ct)).Result;
    }

    public async Task<JournalOperation> Validate(ValidateJournal request, CancellationToken ct = default) =>
        (await Execute(request.CommandId, request.Id, "Validate", Version(request.ExpectedVersion), request, "Validate manual journal", async (db, journal) =>
        {
            var preview = await new GlJournalOperations(db).ValidateAsync(journal!.Id, ct);
            if (!preview.CanPost) throw new InvalidOperationException(string.Join(" ", preview.Errors));
            journal.MarkValidated(clock.GetUtcNow(), Actor());
            await db.SaveChangesAsync(ct); return journal;
        }, ct)).Receipt;

    public async Task<JournalOperation> Cancel(CancelJournal request, CancellationToken ct = default) =>
        (await Execute(request.CommandId, request.Id, "Cancel", Version(request.ExpectedVersion), request, Reason(request.Reason), async (db, journal) =>
        {
            journal!.Cancel(); await db.SaveChangesAsync(ct);
            await Posting.PublishLifecycle(db, journal, JournalEvents.Cancelled, request.CommandId, ct);
            return journal;
        }, ct)).Receipt;

    public async Task<JournalOperation> Reverse(ReverseJournal request, CancellationToken ct = default)
    {
        if (request.ReversalJournalId == Guid.Empty || request.ReversalJournalId == request.Id || request.ReversalJournalId == request.CommandId)
            throw new ArgumentException("Use distinct nonempty original, reversal journal and command UUIDs.");
        return (await Execute(request.CommandId, request.Id, "Reverse", Version(request.ExpectedVersion), request, Reason(request.Reason), async (db, journal) =>
        {
            if (await db.JournalEntries.AnyAsync(j => j.ReversesJournalId == journal!.Id, ct))
                throw new InvalidOperationException("This journal already has a full reversal.");
            return await Posting.ReverseOwnedInTransaction(db, journal!, request.ReversalJournalId, request.CommandId, request.AccountingDate, ct);
        }, ct)).Receipt;
    }

    public async Task<IReadOnlyList<JournalOperation>> History(Guid id, int limit = 100, int offset = 0, CancellationToken ct = default)
    {
        await Require("ReadJournal", id, ct);
        if (limit is < 1 or > 200 || offset < 0) throw new ArgumentException("Use a history limit of 1–200 and nonnegative offset.");
        return await Run<IReadOnlyList<JournalOperation>>(async db =>
        {
            await Require("ReadJournal", id, ct);
            var ledgerId = await db.JournalEntries.AsNoTracking().Where(j => j.Id == id).Select(j => (Guid?)j.LedgerId).SingleOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Journal was not found.");
            await AuthorizeLedgerRead(db, ledgerId, ct);
            return await db.JournalOperations.AsNoTracking().Where(o => o.JournalId == id || o.ResultJournalId == id)
                .OrderByDescending(o => o.OccurredAt).ThenBy(o => o.Id).Skip(offset).Take(limit).ToListAsync(ct);
        }, ct);
    }

    private async Task<Execution> Execute(Guid commandId, Guid journalId, string operation, Guid? expectedVersion, object request,
        string reason, Func<GlDbContext, JournalEntry?, Task<JournalEntry>> action, CancellationToken ct)
    {
        if (commandId == Guid.Empty || journalId == Guid.Empty) throw new ArgumentException("Stable nonempty command and journal UUIDs are required.");
        await Require("MaintainJournal", journalId, ct);
        if (operation is "Validate" or "Cancel" or "Reverse") await Require(operation + "Journal", journalId, ct);
        var json = JsonSerializer.Serialize(request);
        return await Run(async db =>
        {
            await Require("MaintainJournal", journalId, ct);
            if (operation is "Validate" or "Cancel" or "Reverse") await Require(operation + "Journal", journalId, ct);
            var who = Actor();
            if (operation == "CreateAdjustment")
            {
                var ledger = await FinancialContextResolver.Ledger(db, ((CreateJournalDraft)request).LedgerId, ct);
                await Require("PostAdjustments", ledger.Id, ct);
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({commandId.ToString()}, 7353))", ct);
            var journal = await db.JournalEntries.FromSqlInterpolated($"SELECT * FROM gl.journal_entries WHERE id = {journalId} FOR UPDATE")
                .Include(j => j.Postings).SingleOrDefaultAsync(ct);
            if (journal is null && operation is not ("Create" or "CreateAdjustment")) throw new KeyNotFoundException("Journal was not found.");
            if (journal?.SourceModule is not null) throw new ArgumentException("Source journals are managed by their business process; correct them through the owning financial module.");
            if (journal is not null) await Require("PostToLedger", journal.LedgerId, ct);
            if (journal?.PostingIntent == JournalPostingIntent.Adjustment && operation is "Post" or "Reverse")
                await Require("PostAdjustments", journal.LedgerId, ct);
            var previous = await db.JournalOperations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == commandId, ct);
            if (previous is not null)
            {
                if (previous.JournalId != journalId || previous.Operation != operation || previous.Actor != who
                    || !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(previous.Request).GetProperty("Input"), JsonSerializer.Deserialize<JsonElement>(json)))
                    throw new InvalidOperationException("Command UUID belongs to another request or actor.");
                return new Execution(await db.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == previous.ResultJournalId, ct), previous);
            }
            if (journal is not null && expectedVersion is { } version && (version == Guid.Empty || journal.Version != version))
                throw new DbUpdateConcurrencyException("The journal changed. Reload it.");
            var evaluation = await GlJournalDecisions.Evaluate(db, operation, journal, request, ct);
            var result = await action(db, journal);
            var receipt = new JournalOperation(commandId, journalId, result, operation, json, who, clock.GetUtcNow(), reason, evaluation);
            db.JournalOperations.Add(receipt); await db.SaveChangesAsync(ct);
            return new Execution(result, receipt);
        }, ct);
    }

    private async Task<T> Run<T>(Func<GlDbContext, Task<T>> action, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            context.JournalWorkflow = true;
            return await action(context);
        }
        for (var attempt = 0; ; attempt++)
        {
            // Never clone an opened DbConnection.ConnectionString: Npgsql intentionally removes its password.
            // Prefer the host-owned data source; the original EF options support legacy manually constructed hosts.
            var original = context.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().FirstOrDefault()?.ConnectionString;
            await using var connection = dataSource is not null ? await dataSource.OpenConnectionAsync(ct)
                : new NpgsqlConnection(original ?? throw new InvalidOperationException("Supply the original NpgsqlDataSource for standalone journal commands."));
            if (connection.State != ConnectionState.Open) await connection.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection)
                .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options) { JournalWorkflow = true };
            await db.Database.UseTransactionAsync(transaction, ct);
            try { var result = await action(db); await transaction.CommitAsync(ct); return result; }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
    private async Task AuthorizeLedgerRead(GlDbContext db, Guid ledgerId, CancellationToken ct)
    {
        await Require("ReadLedger", ledgerId, ct);
        var legalId = await db.Ledgers.AsNoTracking().Where(l => l.Id == ledgerId).Select(l => l.LegalEntityId).SingleAsync(ct);
        await Require("ReadLegalEntity", legalId, ct);
    }
    private async Task<Account> Account(GlDbContext db, string number, CancellationToken ct)
    {
        await Require("ReadAccount", Guid.Empty, ct);
        var account = await db.Accounts.SingleOrDefaultAsync(a => a.Number == number, ct)
            ?? throw new KeyNotFoundException($"Account '{number}' was not found.");
        await Require("ReadAccount", account.Id, ct);
        if (!account.IsActive) throw new ArgumentException("Select an active account.");
        return account;
    }
    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200
        ? actor.ActorId : throw new InvalidOperationException("A valid journal command actor is required.");
    private static Guid Version(Guid version) => version != Guid.Empty ? version : throw new ArgumentException("An expected journal version is required.");
    private static string Reason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        reason = reason.Trim();
        if (reason.Length > 500 || reason.Any(char.IsControl)) throw new ArgumentException("Use a single-line reason of 1–500 characters.");
        return reason;
    }
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Journal access denied.");
    }
}
