using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.GL;

public sealed record InitializeFinancialBooks(Guid CommandId, Guid LegalEntityId, string LegalEntityName,
    Guid LedgerId, string LedgerName, Guid ChartOfAccountsId, string ChartName,
    Guid FiscalCalendarId, string CalendarName, string Currency = "USD",
    string AccountingBasis = "Accrual", string AccountingPolicy = "US GAAP");

public sealed record FinancialBooksDetail(LegalEntity LegalEntity, Ledger Ledger, ChartOfAccounts Chart,
    FiscalCalendar Calendar)
{
    public FinancialContext Context => new(LegalEntity.Id, Ledger.Id, Chart.Id, Calendar.Id, Ledger.FunctionalCurrency);
}

/// <summary>Explicit setup. No journal, balance, year or open period is created by initialization.</summary>
public sealed class FinancialBooksOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer, IFinancialCompanyBinding? companyBinding = null)
{
    public Task<FinancialBooksDetail?> Get(CancellationToken ct = default) => Run(false, async db =>
    {
        await Require("ReadLedger", Guid.Empty, ct);
        var ledger = await db.Ledgers.AsNoTracking().SingleOrDefaultAsync(ct);
        if (ledger is null) return null;
        await Require("ReadLedger", ledger.Id, ct);
        await Require("ReadLegalEntity", ledger.LegalEntityId, ct);
        if (companyBinding is not null) await companyBinding.RequireCompatible(ledger.LegalEntityId, ct);
        return new FinancialBooksDetail(await db.LegalEntities.AsNoTracking().SingleAsync(e => e.Id == ledger.LegalEntityId, ct),
            ledger, await db.ChartsOfAccounts.AsNoTracking().SingleAsync(c => c.Id == ledger.ChartOfAccountsId, ct),
            await db.FiscalCalendars.AsNoTracking().SingleAsync(c => c.Id == ledger.FiscalCalendarId, ct));
    }, ct);

    public Task<FinancialBooksDetail> Initialize(InitializeFinancialBooks request, CancellationToken ct = default)
    {
        request = Normalize(request);
        return Run(true, async db =>
        {
            await Require("ConfigureLedger", request.LedgerId, ct);
            await Require("ConfigureLegalEntity", request.LegalEntityId, ct);
            // Same local company-identity fence as the explicit company starter; no onboarding dependency.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(739124610)", ct);
            if (companyBinding is not null) await companyBinding.RequireCompatible(request.LegalEntityId, ct);
            var who = actor.ActorId;
            if (string.IsNullOrWhiteSpace(who) || who.Length > 200)
                throw new InvalidOperationException("A valid audit actor is required.");
            // Setup is a database singleton, including concurrent commands with different IDs.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7352, 1)", ct);
            var json = JsonSerializer.Serialize(request);
            var previous = await db.FinancialBooksOperations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == request.CommandId, ct);
            if (previous is not null)
            {
                if (previous.Actor != who || !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(previous.Request),
                        JsonSerializer.Deserialize<JsonElement>(json)))
                    throw new InvalidOperationException("Command UUID belongs to another request or actor.");
                return await Detail(db, previous.LedgerId, ct);
            }
            if (await db.LegalEntities.AnyAsync(ct) || await db.Ledgers.AnyAsync(ct))
                throw new InvalidOperationException("This database already has financial books. Rebinding is not supported.");
            db.LegalEntities.Add(new(request.LegalEntityId, request.LegalEntityName));
            db.ChartsOfAccounts.Add(new(request.ChartOfAccountsId, request.LegalEntityId, request.ChartName));
            db.FiscalCalendars.Add(new(request.FiscalCalendarId, request.LegalEntityId, request.CalendarName));
            db.Ledgers.Add(new(request));
            db.FinancialBooksOperations.Add(new(request.CommandId, request.LedgerId, json, who, clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
            return await Detail(db, request.LedgerId, ct);
        }, ct);
    }

    private static async Task<FinancialBooksDetail> Detail(GlDbContext db, Guid ledgerId, CancellationToken ct)
    {
        var ledger = await db.Ledgers.AsNoTracking().SingleAsync(l => l.Id == ledgerId, ct);
        return new(await db.LegalEntities.AsNoTracking().SingleAsync(l => l.Id == ledger.LegalEntityId, ct), ledger,
            await db.ChartsOfAccounts.AsNoTracking().SingleAsync(c => c.Id == ledger.ChartOfAccountsId, ct),
            await db.FiscalCalendars.AsNoTracking().SingleAsync(c => c.Id == ledger.FiscalCalendarId, ct));
    }

    private static InitializeFinancialBooks Normalize(InitializeFinancialBooks request)
    {
        if (new[] { request.CommandId, request.LegalEntityId, request.LedgerId, request.ChartOfAccountsId, request.FiscalCalendarId }
            .Any(id => id == Guid.Empty)) throw new ArgumentException("Stable nonempty setup UUIDs are required.");
        if (request.Currency != "USD" || request.AccountingBasis != "Accrual")
            throw new ArgumentException("Only USD accrual books are supported. Currency conversion and cash-basis accounting are unavailable.");
        static string Label(string text)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(text);
            var value = text.Trim();
            if (value.Length > 200 || value.Any(char.IsControl)) throw new ArgumentException("Use a single-line label of 1–200 characters.");
            return value;
        }
        return request with { LegalEntityName = Label(request.LegalEntityName), LedgerName = Label(request.LedgerName),
            ChartName = Label(request.ChartName), CalendarName = Label(request.CalendarName), AccountingPolicy = Label(request.AccountingPolicy) };
    }

    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Financial setup access denied.");
    }

    private async Task<T> Run<T>(bool writes, Func<GlDbContext, Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(writes ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, ct);
            await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection)
                .AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options) { FinancialSetupWorkflow = writes };
            await db.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var result = await action(db);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (PostgresException ex) when (writes && attempt < 3 && ex.SqlState is "40001" or "40P01") { }
        }
    }
}
