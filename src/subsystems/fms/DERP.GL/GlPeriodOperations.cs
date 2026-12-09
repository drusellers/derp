using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL;

public sealed record PeriodDraft(Guid Id, string Description);
public sealed record PeriodDetail(LedgerPeriod Period, int DraftCount, IReadOnlyList<PeriodDraft> Drafts,
    IReadOnlyList<PeriodOperation> History);

/// <summary>Fresh units of work: never replay a failed SaveChanges against tracked business state.</summary>
public sealed class GlPeriodOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer)
{
    public Task<IReadOnlyList<LedgerPeriod>> List(int year, CancellationToken ct = default)
    {
        ValidateYear(year);
        return Run<IReadOnlyList<LedgerPeriod>>(false, async db =>
        {
            await Require("ReadAccountingPeriods", Guid.Empty, ct);
            return await db.AccountingPeriods.AsNoTracking().Where(p => p.Year == year).OrderBy(p => p.Month).ToListAsync(ct);
        }, ct);
    }

    public Task<PeriodDetail> Detail(Guid id, CancellationToken ct = default) => Run(false, async db =>
    {
        await Require("ReadAccountingPeriods", id, ct);
        var period = await db.AccountingPeriods.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException("Accounting period was not found.");
        var drafts = db.JournalEntries.AsNoTracking().Where(j => (j.Status == JournalEntryStatus.Draft || j.Status == JournalEntryStatus.Validated)
            && j.AccountingDate >= period.StartDate && j.AccountingDate <= period.EndDate);
        return new PeriodDetail(period, await drafts.CountAsync(ct),
            await drafts.OrderBy(j => j.AccountingDate).ThenBy(j => j.Id).Take(20)
                .Select(j => new PeriodDraft(j.Id, j.Description)).ToListAsync(ct),
            await db.PeriodOperations.AsNoTracking().Where(o => o.Year == period.Year && (o.PeriodId == id || o.PeriodId == null))
                .OrderByDescending(o => o.Sequence).Take(100).ToListAsync(ct));
    }, ct, resource: id);

    public Task<IReadOnlyList<PeriodOperation>> History(int year, int limit = 100, int offset = 0, CancellationToken ct = default)
    {
        ValidateYear(year);
        if (limit is < 1 or > 200 || offset < 0) throw new ArgumentException("Use a history limit of 1–200 and nonnegative offset.");
        return Run<IReadOnlyList<PeriodOperation>>(false, async db =>
        {
            await Require("ReadAccountingPeriods", Guid.Empty, ct);
            return await db.PeriodOperations.AsNoTracking().Where(o => o.Year == year)
                .OrderByDescending(o => o.Sequence).Skip(offset).Take(limit).ToListAsync(ct);
        }, ct);
    }

    public Task<OperationPreview> Preview(Guid id, string operation, CancellationToken ct = default) => Run(false, async db =>
    {
        if (!GlPeriodDecisions.Operations.Contains(operation)) throw new ArgumentException("Choose a registered period transition.");
        await Require("ReadAccountingPeriods", id, ct);
        var permitted = await authorizer.IsAllowed(operation, id, ct);
        var period = await db.AccountingPeriods.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException("Accounting period was not found.");
        return new OperationPreview(id, period.Version, clock.GetUtcNow(), operation,
            GlPeriodDecisions.Evaluate(operation, permitted, GlPeriodDecisions.StateMatches(period, operation)));
    }, ct, resource: id);

    public Task<PeriodOperation> CreateYear(Guid commandId, int year, CancellationToken ct = default)
    {
        ValidateYear(year);
        return Run(true, async db =>
        {
            await Require("CreateYear", Guid.Empty, ct);
            var who = Actor();
            Command(commandId);
            // Serialize setup and replay for a year; no lock or record exists yet for its months.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(7351, {year})", ct);
            var ledger = await FinancialContextResolver.Ledger(db, null, ct);
            await Require("ConfigureLedger", ledger.Id, ct);
            var request = JsonSerializer.Serialize(new { Year = year });
            if (await Previous(db, commandId, request, "CreateYear", who, ct) is { } old) return old;
            var evaluation = GlPeriodDecisions.Evaluate("CreateYear", true, !await db.AccountingPeriods.AnyAsync(p => p.Year == year, ct));
            Check("CreateYear", evaluation);
            var fiscalYear = new FiscalYear(ledger.FiscalCalendarId, year);
            var fiscalPeriods = Enumerable.Range(1, 12).Select(month => new FiscalPeriod(fiscalYear, month)).ToArray();
            db.FiscalYears.Add(fiscalYear); db.FiscalPeriods.AddRange(fiscalPeriods);
            db.AccountingPeriods.AddRange(fiscalPeriods.Select(period => new LedgerPeriod(ledger, period)));
            var receipt = new PeriodOperation(commandId, year, null, "CreateYear", request, who, clock.GetUtcNow(),
                "Created twelve future calendar months; explicitly open each month before posting.", null, AccountingPeriodStatus.Future, null, evaluation);
            db.PeriodOperations.Add(receipt);
            await db.SaveChangesAsync(ct);
            return receipt;
        }, ct, "CreateYear");
    }

    public Task<PeriodOperation> Open(Guid commandId, Guid id, Guid expectedVersion, string reason, CancellationToken ct = default) =>
        Transition(commandId, id, expectedVersion, reason, "OpenPeriod", ct);

    public Task<PeriodOperation> Restrict(Guid commandId, Guid id, Guid expectedVersion, string reason, CancellationToken ct = default) =>
        Transition(commandId, id, expectedVersion, reason, "RestrictPeriod", ct);

    public Task<PeriodOperation> PermanentlyClose(Guid commandId, Guid id, Guid expectedVersion, string reason, CancellationToken ct = default) =>
        Transition(commandId, id, expectedVersion, reason, "PermanentlyClosePeriod", ct);

    public Task<PeriodOperation> Close(Guid commandId, Guid id, Guid expectedVersion, string reason, CancellationToken ct = default) =>
        Transition(commandId, id, expectedVersion, reason, "ClosePeriod", ct);

    public Task<PeriodOperation> Reopen(Guid commandId, Guid id, Guid expectedVersion, string reason, CancellationToken ct = default) =>
        Transition(commandId, id, expectedVersion, reason, "ReopenPeriod", ct);

    private Task<PeriodOperation> Transition(Guid commandId, Guid id, Guid expectedVersion, string reason, string operation, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        reason = reason.Trim();
        if (reason.Length > 500 || reason.Any(char.IsControl)) throw new ArgumentException("Use a single-line reason of 1–500 characters.");
        return Run(true, async db =>
        {
            await Require(operation, id, ct);
            var who = Actor();
            Command(commandId);
            var request = JsonSerializer.Serialize(new { PeriodId = id, ExpectedVersion = expectedVersion, Reason = reason });
            // Lock before checking replay as concurrent identical commands may still be committing.
            var period = await db.AccountingPeriods.FromSqlInterpolated($"SELECT * FROM gl.accounting_periods WHERE id = {id} FOR UPDATE")
                .SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException("Accounting period was not found.");
            if (await Previous(db, commandId, request, operation, who, ct) is { } old) return old;
            if (expectedVersion == Guid.Empty || period.Version != expectedVersion)
                throw new DbUpdateConcurrencyException("The accounting period changed. Reload it before saving.");
            var evaluation = GlPeriodDecisions.Evaluate(operation, true, GlPeriodDecisions.StateMatches(period, operation));
            Check(operation, evaluation);
            var before = period.Status;
            period.Transition(GlPeriodDecisions.Target(operation));
            // The shared audit interceptor assigns the persisted version. Record that actual token,
            // not the provisional domain token; both saves remain in this one transaction.
            await db.SaveChangesAsync(ct);
            var receipt = new PeriodOperation(commandId, period.Year, id, operation, request, who, clock.GetUtcNow(),
                reason, before, period.Status, period.Version, evaluation);
            db.PeriodOperations.Add(receipt);
            await db.SaveChangesAsync(ct);
            return receipt;
        }, ct, operation, id);
    }

    private static void Check(string operation, DecisionEvaluation evaluation)
    {
        if (evaluation.Outcome == "blocked") throw new OperationBlockedException(operation, evaluation);
    }
    public static void ValidateYear(int year)
    {
        if (year is < 1 or > 9999) throw new ArgumentException("Year must be between 1 and 9999.");
    }
    private static void Command(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("A stable caller command UUID is required.");
    }
    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200
        ? actor.ActorId : throw new InvalidOperationException("A valid audit actor is required.");
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Accounting period operation denied.");
    }
    private static async Task<PeriodOperation?> Previous(GlDbContext db, Guid id, string request, string operation, string who, CancellationToken ct)
    {
        var old = await db.PeriodOperations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct);
        if (old is not null && (old.Operation != operation || old.Actor != who
            || !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(old.Request), JsonSerializer.Deserialize<JsonElement>(request))))
            throw new InvalidOperationException("Command UUID belongs to another request or actor.");
        return old;
    }

    private async Task<T> Run<T>(bool writes, Func<GlDbContext, Task<T>> action, CancellationToken ct,
        string permission = "ReadAccountingPeriods", Guid resource = default)
    {
        await Require(permission, resource, ct);
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(writes ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, ct);
            await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection)
                .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options) { PeriodWorkflow = writes };
            await db.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var result = await action(db);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception ex) when (writes && attempt < 3 && Retryable(ex)) { }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
