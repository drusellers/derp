using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.Data;
using DERP.GL;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.FunctionalDesign;

public sealed record DesignSummary(Guid Id, string Name, string DefinitionId, int DefinitionVersion, string EnvironmentName, string Status, Guid Version);

/// <summary>Versioned interviews and reviewed database configuration. Domain setup and runtime composition remain with their owners.</summary>
public sealed class FunctionalDesignOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public Task<IReadOnlyList<DesignSummary>> List(int limit = 50, int offset = 0, CancellationToken ct = default) => Run<IReadOnlyList<DesignSummary>>(false, async s =>
    {
        if (limit is < 1 or > 200 || offset < 0) throw new ArgumentException("Limit must be 1–200; offset cannot be negative.");
        await Require("ListFunctionalDesigns", Guid.Empty, ct);
        var rows = await s.Design.Sessions.AsNoTracking().OrderByDescending(d => d.CreatedAt).ThenBy(d => d.Id).Skip(offset).Take(limit)
            .Select(d => new DesignSummary(d.Id, d.Name, d.DefinitionId, d.DefinitionVersion, d.EnvironmentName, d.Status, d.Version)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadFunctionalDesign", row.Id, ct);
        return rows;
    }, ct);

    /// <summary>Count and page Draft interviews only, authorizing every counted interview.</summary>
    public Task<(long Count, IReadOnlyList<DesignSummary> Rows)> DraftWork(int page = 1,
        CancellationToken ct = default) => Run<(long, IReadOnlyList<DesignSummary>)>(false, async s =>
    {
        if (page is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(page));
        await Require("ListFunctionalDesigns", Guid.Empty, ct);
        var query = s.Design.Sessions.AsNoTracking().Where(d => d.Status == "Draft");
        long count = 0;
        await foreach (var id in query.Select(d => d.Id).AsAsyncEnumerable().WithCancellation(ct))
        {
            await Require("ReadFunctionalDesign", id, ct);
            count++;
        }
        var rows = await query.OrderBy(d => d.CreatedAt).ThenBy(d => d.Name).ThenBy(d => d.Id)
            .Skip((page - 1) * 20).Take(20)
            .Select(d => new DesignSummary(d.Id, d.Name, d.DefinitionId, d.DefinitionVersion, d.EnvironmentName, d.Status, d.Version))
            .ToListAsync(ct);
        return (count, rows);
    }, ct);

    public Task<DesignDetail> Detail(Guid id, CancellationToken ct = default) => Run(false, async s =>
    {
        await Require("ReadFunctionalDesign", id, ct);
        var session = await Interview(s, id, ct);
        return new DesignDetail(session, Definition(session), await s.Design.Operations.AsNoTracking().Where(o => o.SessionId == id).OrderBy(o => o.Sequence).ToListAsync(ct));
    }, ct);

    public Task<DesignOperation> Receipt(Guid id, CancellationToken ct = default) => Run(false, async s =>
    {
        await Require("ReadFunctionalDesignReceipt", id, ct);
        var receipt = await s.Design.Operations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new KeyNotFoundException("FDD receipt was not found.");
        await Require("ReadFunctionalDesign", receipt.SessionId, ct);
        return receipt;
    }, ct);

    public async Task<string> Export(Guid id, CancellationToken ct = default) => DesignDocuments.Export((await Detail(id, ct)).Session);

    public Task<DesignCommandResult> Create(CreateDesign request, CancellationToken ct = default) => Run(true, async s =>
    {
        await Require("CreateFunctionalDesign", request.SessionId, ct);
        Command(request.CommandId);
        var canonical = Json(request);
        if (await Previous(s, request.CommandId, request.SessionId, "CreateDesign", canonical, ct) is { } old) return old;
        if (request.SessionId == Guid.Empty || string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200
            || request.Name.Any(char.IsControl) || request.EnvironmentName?.Any(char.IsControl) == true
            || ConfigurationKeys.NormalizeEnvironmentName(request.EnvironmentName).Length > ConfigurationDataDefaults.EnvironmentNameMaxLength)
            throw new ArgumentException("Session identity and a single-line name (1–200 characters) are required; scope must be single-line and fit 100 characters.");
        var definition = DesignCatalog.Get(request.DefinitionId, request.DefinitionVersion);
        if (await s.Design.Sessions.AnyAsync(d => d.Id == request.SessionId, ct)) throw new InvalidOperationException("Interview identity is already in use.");
        var session = new DesignSession(request.SessionId, request.Name.Trim(), definition, ConfigurationKeys.NormalizeEnvironmentName(request.EnvironmentName));
        _ = DesignDocuments.Export(session); // Published definitions must produce a bounded exchange artifact.
        var evaluation = Evaluate("CreateDesign", ("valid", true));
        s.Design.Add(session); await s.Design.SaveChangesAsync(ct);
        return await Record(s, request.CommandId, session, "CreateDesign", canonical, definition.Header, evaluation, ct);
    }, ct);

    public Task<DesignCommandResult> SaveAnswers(Guid id, SaveDesignAnswers request, CancellationToken ct = default) => Run(true, async s =>
    {
        await Require("AnswerFunctionalDesign", id, ct); await Require("ReadFunctionalDesign", id, ct);
        Command(request.CommandId);
        if (request.Answers is null || request.Answers.Count is < 1 or > 100 || request.Answers.Any(a => a is null)
            || request.Answers.Select(a => a.QuestionId).Distinct().Count() != request.Answers.Count) throw new ArgumentException("Supply 1–100 distinct typed answers.");
        if (request.Answers.Any(a => a.Reviewed)) await Require("ReviewFunctionalDesignDecision", id, ct);
        var session = await Interview(s, id, ct); var definition = Definition(session);
        var normalized = request.Answers.Select(a => DesignDocuments.Normalize(definition, a)).OrderBy(a => a.QuestionId).ToArray();
        var canonical = Json(new { request.ExpectedVersion, Answers = normalized });
        if (await Previous(s, request.CommandId, id, "SaveDesignAnswers", canonical, ct) is { } old) return old;
        Version(session, request.ExpectedVersion);
        var answers = session.Answers().ToDictionary(a => a.QuestionId);
        foreach (var answer in normalized)
        {
            if (answer.Value.ValueKind == JsonValueKind.Null) answers.Remove(answer.QuestionId);
            else answers[answer.QuestionId] = answer;
        }
        session.ReplaceAnswers(answers.Values.ToArray());
        _ = DesignDocuments.Export(session); // Keep the complete question/answer artifact importable within format limits.
        session.Version = Guid.NewGuid();
        await s.Design.SaveChangesAsync(ct);
        return await Record(s, request.CommandId, session, "SaveDesignAnswers", canonical,
            new { session.DefinitionHash, Answers = session.Answers() }, Evaluate("SaveDesignAnswers", ("version", true), ("answers", true)), ct);
    }, ct);

    public async Task<DesignCommandResult> Import(Guid id, ImportDesignAnswers request, CancellationToken ct = default)
    {
        var document = DesignDocuments.ReadAnswers(request.Markdown);
        var detail = await Detail(id, ct); var header = document.Header;
        if (header.SessionId != id || header.DefinitionId != detail.Session.DefinitionId || header.DefinitionVersion != detail.Session.DefinitionVersion || header.DefinitionHash != detail.Session.DefinitionHash || header.Name != detail.Session.Name || header.EnvironmentName != detail.Session.EnvironmentName)
            throw new ArgumentException("Answer document identity/version/hash does not match this retained interview. Imported question text is never executed.");
        return await SaveAnswers(id, new(request.CommandId, header.SessionVersion, document.Answers), ct);
    }

    public Task<DesignPlan> Preview(Guid id, CancellationToken ct = default) => Run(false, async s =>
    {
        await Require("ReadFunctionalDesign", id, ct);
        var session = await Interview(s, id, ct);
        return DesignBindings.Plan(session, Definition(session), await Facts(s, session, false, ct), clock.GetUtcNow());
    }, ct);

    public Task<DesignCommandResult> Apply(Guid id, ApplyDesign request, CancellationToken ct = default) => Run(true, async s =>
    {
        await Require("ApplyFunctionalDesign", id, ct); await Require("ReadFunctionalDesign", id, ct);
        Command(request.CommandId);
        if (string.IsNullOrWhiteSpace(request.PlanFingerprint)) throw new ArgumentException("Review a fresh plan and supply its fingerprint.");
        var canonical = Json(request);
        if (await Previous(s, request.CommandId, id, "ApplyDesign", canonical, ct) is { } old)
        {
            // Retried application still requires the configuration-write permission.
            await Require("WriteConfiguration", Guid.Empty, ct);
            return old;
        }
        var session = await Interview(s, id, ct); Version(session, request.ExpectedVersion);
        await Require("WriteConfiguration", Guid.Empty, ct);
        var plan = DesignBindings.Plan(session, Definition(session), await Facts(s, session, true, ct), clock.GetUtcNow());
        var evaluation = Evaluate("ApplyDesign", ("version", true), ("ready", plan.CanApply), ("reviewed", plan.Fingerprint == request.PlanFingerprint));
        Ready(evaluation);
        var targetKeys = plan.Changes.Select(c => ConfigurationKeys.NormalizeKey(c.Key)).ToArray();
        var entries = await s.Configuration.ConfigurationEntries.IgnoreQueryFilters().Where(e => targetKeys.Contains(e.NormalizedKey) && e.EnvironmentName == session.EnvironmentName).ToListAsync(ct);
        var values = plan.Changes.Where(c => c.Action != "Unchanged").Select(c =>
        {
            var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(c.Key));
            return new DerpConfigurationValue(c.Key, c.Value, session.EnvironmentName, old?.ContentType ?? "text/plain", old?.Description ?? $"FDD {session.Id}: {c.QuestionId}");
        }).ToArray();
        await new DerpConfigurationStore(s.Configuration).SetManyAsync(values, ct);
        session.Applied(plan.Fingerprint); session.Version = Guid.NewGuid();
        await s.Design.SaveChangesAsync(ct);
        return await Record(s, request.CommandId, session, "ApplyDesign", canonical, plan, evaluation, ct);
    }, ct);

    private async Task<DesignFacts> Facts(Session s, DesignSession session, bool command, CancellationToken ct)
    {
        await Require("ReadFunctionalDesignFacts", session.Id, ct); await Require("ReadConfiguration", Guid.Empty, ct);
        var definition = Definition(session);
        var keys = DesignBindings.ConfigurationKeysFor(definition).Select(ConfigurationKeys.NormalizeKey).ToArray();
        var scopes = new[] { "", session.EnvironmentName }.Distinct().ToArray();
        var config = command
            ? await s.Configuration.ConfigurationEntries.FromSqlInterpolated($"SELECT * FROM configuration.configuration_entries WHERE normalized_key = ANY({keys}) AND environment_name = ANY({scopes}) ORDER BY id FOR SHARE")
                .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)
            : await s.Configuration.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking().Where(c => keys.Contains(c.NormalizedKey) && scopes.Contains(c.EnvironmentName)).ToListAsync(ct);
        var answers = session.Answers().ToDictionary(a => a.QuestionId);
        var active = DesignDocuments.Active(definition, session.Answers());
        var references = definition.Questions.Where(q => q.Kind == "reference" && active.Contains(q.Id) && answers.ContainsKey(q.Id)).ToArray();
        var accountNumbers = references.Where(q => q.Reference == "gl-account").Select(q => answers[q.Id].Value.GetString()!)
            .Concat(config.Where(c => c.Key.StartsWith("Sales:Accounts:", StringComparison.OrdinalIgnoreCase) || c.Key.StartsWith("Purchasing:Accounts:", StringComparison.OrdinalIgnoreCase)).Select(c => c.Value.Trim())).Distinct().ToArray();
        var accounts = command ? await s.Gl.Accounts.FromSqlInterpolated($"SELECT * FROM gl.accounts WHERE number = ANY({accountNumbers}) ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct)
            : await s.Gl.Accounts.AsNoTracking().Where(a => accountNumbers.Contains(a.Number)).ToListAsync(ct);
        var facts = new List<DesignReference>();
        if (definition.Header.Id == "accounting-periods" && definition.Header.Version >= 3)
        {
            await Require("ReadLedger", Guid.Empty, ct);
            var ledgers = await s.Gl.Ledgers.AsNoTracking().Where(l => l.IsPrimary).ToListAsync(ct);
            foreach (var ledger in ledgers)
            {
                await Require("ReadLedger", ledger.Id, ct);
                await Require("ReadLegalEntity", ledger.LegalEntityId, ct);
                var entity = await s.Gl.LegalEntities.AsNoTracking().SingleAsync(e => e.Id == ledger.LegalEntityId, ct);
                facts.Add(new("financial-ledger", $"{ledger.FunctionalCurrency}:{ledger.AccountingBasis}", ledger.Id, ledger.Version, entity.IsActive));
                facts.Add(new("financial-legal-entity", entity.Name, entity.Id, entity.Version, entity.IsActive));
                var chart = await s.Gl.ChartsOfAccounts.AsNoTracking().SingleAsync(c => c.Id == ledger.ChartOfAccountsId, ct);
                var calendar = await s.Gl.FiscalCalendars.AsNoTracking().SingleAsync(c => c.Id == ledger.FiscalCalendarId, ct);
                facts.Add(new("financial-chart", chart.Name, chart.Id, chart.Version, true));
                facts.Add(new("financial-calendar", calendar.Kind, calendar.Id, calendar.Version, true));
            }
        }
        if (definition.Header.Id == "accounting-periods" && answers.TryGetValue("setup-year", out var yearAnswer)
            && int.TryParse(yearAnswer.Value.GetString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var setupYear) && setupYear is >= 1 and <= 9999)
        {
            await Require("ReadAccountingPeriods", Guid.Empty, ct);
            var periods = command
                ? await s.Gl.AccountingPeriods.FromSqlInterpolated($"SELECT * FROM gl.accounting_periods WHERE year = {setupYear} ORDER BY month FOR SHARE").AsNoTracking().ToListAsync(ct)
                : await s.Gl.AccountingPeriods.AsNoTracking().Where(p => p.Year == setupYear).OrderBy(p => p.Month).ToListAsync(ct);
            foreach (var period in periods)
            {
                await Require("ReadAccountingPeriods", period.Id, ct);
                facts.Add(new("accounting-period", $"{period.Year:D4}-{period.Month:D2}", period.Id, period.Version,
                    period.Status == AccountingPeriodStatus.Open));
            }
        }
        foreach (var account in accounts)
        { await Require("ReadAccount", account.Id, ct); facts.Add(new("gl-account", account.Number, account.Id, account.Version, account.IsActive, account.Type)); }
        var customerNumbers = references.Where(q => q.Reference == "customer").Select(q => answers[q.Id].Value.GetString()!).Distinct().ToArray();
        var exemptIds = new List<Guid>();
        foreach (var question in definition.Questions.Where(q => q.Binding == "stub-exemptions" && active.Contains(q.Id) && answers.ContainsKey(q.Id)))
        {
            try
            {
                var exemptions = DERP.Tax.StubTaxOptions.Parse<DERP.Tax.StubTaxExemption>(answers[question.Id].Value.GetRawText());
                DERP.Tax.StubTaxOptions.ValidateExemptions(exemptions);
                exemptIds.AddRange(exemptions.Select(e => e.CustomerId));
            }
            catch (ArgumentException) { /* The planner reports invalid explicit answers as blockers. */ }
        }
        var customerIds = exemptIds.Distinct().ToArray();
        var customers = command ? await s.Customers.Customers.FromSqlInterpolated($"SELECT * FROM customers.customers WHERE customer_number = ANY({customerNumbers}) OR id = ANY({customerIds}) ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct)
            : await s.Customers.Customers.AsNoTracking().Where(c => customerNumbers.Contains(c.Number) || customerIds.Contains(c.Id)).ToListAsync(ct);
        foreach (var customer in customers)
        {
            await Require("ReadCustomer", customer.Id, ct); facts.Add(new("customer", customer.Number, customer.Id, customer.Version, customer.IsActive));
            if (!customerNumbers.Contains(customer.Number)) continue; // Exemption setup does not require addresses.
            var shipTo = command
                ? await s.Customers.ShipTos.FromSqlInterpolated($"SELECT * FROM customers.ship_tos WHERE customer_id = {customer.Id} AND is_active ORDER BY id LIMIT 1 FOR SHARE").AsNoTracking().SingleOrDefaultAsync(ct)
                : await s.Customers.ShipTos.AsNoTracking().Where(a => a.CustomerId == customer.Id && a.IsActive).OrderBy(a => a.Id).FirstOrDefaultAsync(ct);
            if (shipTo is not null)
            { await Require("ReadCustomerAddress", shipTo.Id, ct); facts.Add(new("ship-to", shipTo.Code, shipTo.Id, shipTo.Version, shipTo.IsActive, CustomerId: customer.Id)); }
        }
        var binReferences = references.Where(q => q.Reference == "warehouse-bin").Select(q => answers[q.Id].Value.GetString()!).ToArray();
        var locationCodes = references.Where(q => q.Reference == "warehouse").Select(q => answers[q.Id].Value.GetString()!)
            .Concat(binReferences.Select(r => r.Split('/')[0])).Distinct().ToArray();
        var warehouses = locationCodes.Length == 0 ? [] : command
            ? await s.Warehouses.Warehouses.FromSqlInterpolated($"SELECT * FROM warehouse.warehouses WHERE warehouse_code = ANY({locationCodes}) ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct)
            : await s.Warehouses.Warehouses.AsNoTracking().Where(l => locationCodes.Contains(l.Code)).ToListAsync(ct);
        foreach (var warehouse in warehouses)
        {
            await Require("ReadWarehouse", warehouse.Id, ct);
            facts.Add(new("warehouse", warehouse.Code, warehouse.Id, warehouse.Version, warehouse.IsActive,
                AddressComplete: DERP.OrderToCash.FreightOptions.Ready(warehouse),
                AddressFingerprint: DesignDocuments.Hash(warehouse.AddressJson ?? ""), DefaultBinId: warehouse.DefaultBinId, RequirePicking: warehouse.RequirePicking, RequirePacking: warehouse.RequirePacking));
        }
        if (definition.Header.Id is "warehouse-setup" or "warehouse-execution")
        {
            var warehouseIds = warehouses.Select(w => w.Id).ToArray();
            var defaults = warehouses.Select(w => w.DefaultBinId).ToArray();
            var codes = binReferences.Select(r => r.Split('/')[1]).ToArray();
            var bins = command
                ? await s.Warehouses.Bins.FromSqlInterpolated($"SELECT * FROM warehouse.bins WHERE warehouse_id=ANY({warehouseIds}) AND (id=ANY({defaults}) OR bin_code=ANY({codes})) ORDER BY warehouse_id,id FOR SHARE").AsNoTracking().ToListAsync(ct)
                : await s.Warehouses.Bins.AsNoTracking().Where(b => warehouseIds.Contains(b.WarehouseId) && (defaults.Contains(b.Id) || codes.Contains(b.Code))).ToListAsync(ct);
            foreach (var bin in bins)
            {
                await Require("ReadWarehouse", bin.Id, ct);
                facts.Add(new("warehouse-bin", warehouses.Single(w => w.Id == bin.WarehouseId).Code + "/" + bin.Code,
                    bin.Id, bin.Version, bin.IsActive, WarehouseId: bin.WarehouseId));
            }
        }
        var retainedAr = config.Where(c => c.NormalizedKey == ConfigurationKeys.NormalizeKey("Sales:Accounts:Receivables")).Select(c => c.Value.Trim()).ToArray();
        var arIds = accounts.Where(a => retainedAr.Contains(a.Number)).Select(a => a.Id).ToArray();
        var usedIds = await s.Gl.Postings.Where(p => arIds.Contains(p.AccountId)
            && s.Gl.JournalEntries.Any(j => j.Id == p.JournalEntryId && j.Status == JournalEntryStatus.Posted)).Select(p => p.AccountId).Distinct().ToArrayAsync(ct);
        var usedPurchaseControls = new Dictionary<string, IReadOnlyList<string>>();
        if (definition.Header.Id == "purchasing-posting")
            foreach (var role in DERP.ProcureToPay.PurchasePostingPolicy.Roles.Where(r => r.Key != "Purchasing:Accounts:Cash"))
            {
                var retained = config.Where(c => c.NormalizedKey == ConfigurationKeys.NormalizeKey(role.Key)).Select(c => c.Value.Trim()).ToArray();
                var ids = accounts.Where(a => retained.Contains(a.Number)).Select(a => a.Id).ToArray();
                var used = await s.Gl.Postings.Where(p => ids.Contains(p.AccountId)
                    && s.Gl.JournalEntries.Any(j => j.Id == p.JournalEntryId && j.Status == JournalEntryStatus.Posted))
                    .Select(p => p.AccountId).Distinct().ToArrayAsync(ct);
                usedPurchaseControls[role.Key] = accounts.Where(a => used.Contains(a.Id)).Select(a => a.Number).Order(StringComparer.Ordinal).ToArray();
            }
        return new(s.Connection.Database, config, facts, accounts.Where(a => usedIds.Contains(a.Id)).Select(a => a.Number).Order(StringComparer.Ordinal).ToArray(), $"{s.Connection.Host}:{s.Connection.Port}")
        { UsedPurchaseControls = usedPurchaseControls };
    }

    private static DesignDefinition Definition(DesignSession session)
    {
        var definition = DesignDocuments.ReadDefinition(session.DefinitionMarkdown);
        if (definition.Hash != session.DefinitionHash || definition.Header.Id != session.DefinitionId || definition.Header.Version != session.DefinitionVersion)
            throw new InvalidOperationException("Retained definition identity/hash is inconsistent.");
        return definition;
    }
    private static async Task<DesignSession> Interview(Session s, Guid id, CancellationToken ct) =>
        await s.Design.Sessions.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new KeyNotFoundException("FDD interview was not found.");
    private static void Command(Guid id) { if (id == Guid.Empty) throw new ArgumentException("A stable caller command UUID is required."); }
    private static void Version(DesignSession session, Guid version)
    { if (version == Guid.Empty || session.Version != version) throw new DbUpdateConcurrencyException("Interview changed; reload answers and review a new plan."); }
    private static string Json(object value) => JsonSerializer.Serialize(value, DesignDocuments.Json);
    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200 ? actor.ActorId : throw new ArgumentException("A valid actor is required.");
    private async Task Require(string verb, Guid id, CancellationToken ct)
    { if (!await authorizer.IsAllowed(verb, id, ct)) throw new UnauthorizedAccessException("Functional design access denied."); }
    private static DecisionEvaluation Evaluate(string verb, params (string Key, bool Value)[] facts)
    {
        var byId = facts.ToDictionary(f => f.Key, f => f.Value);
        return DesignGraphs.Get(verb).Evaluate(id => id == "permitted" || byId[id]);
    }
    private static void Ready(DecisionEvaluation evaluation)
    { if (evaluation.Outcome is "blocked" or "denied") throw new OperationBlockedException(evaluation.GraphId!, evaluation); }
    private async Task<DesignCommandResult?> Previous(Session s, Guid id, Guid session, string verb, string request, CancellationToken ct)
    {
        var old = await s.Design.Operations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct);
        if (old is null) return null;
        if (old.SessionId != session || old.Operation != verb || old.Request != request || old.Actor != Actor()) throw new InvalidOperationException("Command UUID belongs to another request or actor.");
        return JsonSerializer.Deserialize<DesignCommandResult>(old.ResultJson, DesignDocuments.Json)!;
    }
    private async Task<DesignCommandResult> Record(Session s, Guid command, DesignSession session, string verb, string request, object evidence, DecisionEvaluation evaluation, CancellationToken ct)
    {
        var result = new DesignCommandResult(command, session.Id, session.Version, session.Status, evaluation);
        s.Design.Operations.Add(new(command, session.Id, verb, request, Actor(), result, evidence, evaluation));
        await s.Design.SaveChangesAsync(ct); return result;
    }
    private async Task<T> Run<T>(bool write, Func<Session, Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(write ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, ct);
            await using var s = await Session.Open(connection, transaction, new AuditingSaveChangesInterceptor(clock, actor), write, ct);
            if (!write) await s.Design.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
            try { var result = await action(s); await transaction.CommitAsync(ct); return result; }
            catch (Exception ex) when (write && attempt < 3 && Retryable(ex)) { }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" } or DbUpdateConcurrencyException) return true;
        return false;
    }
    private sealed class Session : IAsyncDisposable
    {
        internal required NpgsqlConnection Connection { get; init; }
        internal required FunctionalDesignDbContext Design { get; init; }
        internal required ConfigurationDbContext Configuration { get; init; }
        internal required GlDbContext Gl { get; init; }
        internal required CustomersDbContext Customers { get; init; }
        internal required WarehouseDbContext Warehouses { get; init; }
        internal static async Task<Session> Open(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit, bool write, CancellationToken ct)
        {
            DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseNpgsql(connection, pg => pg.UseParadeDb()).AddInterceptors(audit).Options;
            var s = new Session { Connection = connection, Design = new(Options<FunctionalDesignDbContext>()) { Workflow = write },
                Configuration = new(Options<ConfigurationDbContext>()), Gl = new(Options<GlDbContext>()), Customers = new(Options<CustomersDbContext>()), Warehouses = new(Options<WarehouseDbContext>()) };
            try { foreach (var context in new DbContext[] { s.Design, s.Configuration, s.Gl, s.Customers, s.Warehouses }) await context.Database.UseTransactionAsync(transaction, ct); return s; }
            catch { await s.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync() { await Design.DisposeAsync(); await Configuration.DisposeAsync(); await Gl.DisposeAsync(); await Customers.DisposeAsync(); await Warehouses.DisposeAsync(); }
    }
}
