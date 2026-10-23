using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using DERP.Locations;
using DERP.ProcureToPay;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Planning;

/// <summary>On-demand recommendations and explicit buyer conversion. Never reservations or automatic buying.</summary>
public sealed class PurchaseProposalOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer)
{
    public static DecisionGraph Graph(string verb, int version = 1)
    {
        if (version != 1) throw new ArgumentException("Unknown proposal graph version.");
        var gates = verb switch
        {
            "RefreshPurchaseProposals" => new[] { ("complete", "Planning inputs are complete?"), ("location", "Receiving location is active?") },
            "ConvertPurchaseProposals" => new[] { ("complete", "Planning inputs are complete?"), ("location", "Receiving location is active?"),
                ("supplier", "Buyer selected an eligible supplier?"), ("current", "Selected versions and quantities still cover current demand?") },
            _ => throw new ArgumentException("Unknown proposal operation.")
        };
        var outcome = verb == "RefreshPurchaseProposals" ? "refreshed" : "converted";
        return new(verb, version, "permitted", new[] { new DecisionNode("permitted", "Actor may perform this operation?", gates[0].Item1, "denied") }
            .Concat(gates.Select((g, i) => new DecisionNode(g.Item1, g.Item2, i + 1 == gates.Length ? outcome : gates[i + 1].Item1, "blocked"))).ToArray(),
            [new(outcome, outcome), new("blocked", "Resolve changed or incomplete planning facts"), new("denied", "Permission denied")]);
    }

    public Task<ProposalPlan> Preview(Guid item, Guid location, DateOnly date, CancellationToken ct = default) =>
        Run(false, s => Plan(s, item, location, date, ct), ct);

    public Task<IReadOnlyList<PurchaseProposal>> List(Guid item, Guid location, bool includeSuperseded = false,
        int limit = 100, int offset = 0, CancellationToken ct = default) => Run<IReadOnlyList<PurchaseProposal>>(false, async s =>
    {
        await Read(item, location, ct);
        if (limit is < 1 or > 1000 || offset < 0) throw new ArgumentException("Limit must be 1–1000; offset cannot be negative.");
        if (item == Guid.Empty || location == Guid.Empty) throw new ArgumentException("Item and location are required.");
        var rows = await s.Db.Proposals.AsNoTracking().Where(p => p.ItemId == item && p.LocationId == location && (includeSuperseded || !p.Superseded))
            .OrderBy(p => p.NeedDate).ThenBy(p => p.Id).Skip(offset).Take(limit).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadPurchaseProposal", row.Id, ct);
        await AuthorizeEvidence(s, rows.Select(r => r.EvidenceJson), ct);
        return rows;
    }, ct);

    /// <summary>Cross-scope outstanding work, not a fresh shortage calculation or conversion approval.
    /// All matches are authorized before returning a count, including records off the requested page.</summary>
    public Task<(long Count, IReadOnlyList<PurchaseProposal> Rows)> OutstandingWork(int page = 1,
        CancellationToken ct = default) => Run<(long, IReadOnlyList<PurchaseProposal>)>(false, async s =>
    {
        if (page is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(page));
        var query = s.Db.Proposals.AsNoTracking().Where(p => !p.Superseded && p.Quantity > p.ConvertedQuantity);
        // Batches bound retained evidence in memory; no per-proposal database lookups.
        long count = 0;
        Guid? after = null;
        while (true)
        {
            var batchQuery = query;
            if (after is { } id) batchQuery = batchQuery.Where(p => p.Id.CompareTo(id) > 0);
            var batch = await batchQuery.OrderBy(p => p.Id).Take(100).ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var row in batch)
            {
                await Read(row.ItemId, row.LocationId, ct);
                await Require("ReadPurchaseProposal", row.Id, ct);
            }
            await AuthorizeEvidence(s, batch.Select(p => p.EvidenceJson), ct);
            count += batch.Count;
            after = batch[^1].Id;
        }
        var rows = await query.OrderBy(p => p.NeedDate).ThenBy(p => p.Id)
            .Skip((page - 1) * 20).Take(20).ToListAsync(ct);
        return (count, rows);
    }, ct);

    public Task<ProposalDetail> Detail(Guid id, CancellationToken ct = default) => Run(false, async s =>
    {
        await Require("ReadPurchaseProposal", id, ct);
        var proposal = await s.Db.Proposals.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException("Proposal was not found.");
        await Read(proposal.ItemId, proposal.LocationId, ct);
        var links = await s.Db.Allocations.AsNoTracking().Where(a => a.ProposalId == id).OrderBy(a => a.Id).ToListAsync(ct);
        foreach (var order in links.Select(l => l.PurchaseOrderId).Distinct()) await Require("ReadPurchaseOrder", order, ct);
        var commands = links.Select(l => l.CommandId).Append(proposal.RefreshId).Concat(proposal.SupersededById is { } superseding ? new[] { superseding } : []).ToArray();
        var history = await s.Db.Operations.AsNoTracking().Where(o => commands.Contains(o.Id)).OrderBy(o => o.Sequence).ToListAsync(ct);
        await AuthorizeEvidence(s, history.Select(h => h.EvidenceJson).Append(proposal.EvidenceJson), ct);
        return new ProposalDetail(proposal, links, history);
    }, ct);

    public Task<OperationPreview> ExplainRefresh(ProposalRefresh request, CancellationToken ct = default) => Run(false, async s =>
    {
        Validate(request.ItemId, request.LocationId, request.PlanningDate);
        await Read(request.ItemId, request.LocationId, ct);
        var permitted = await Allowed("RefreshPurchaseProposals", request.ItemId, request.LocationId, ct);
        var evaluation = !permitted ? Graph("RefreshPurchaseProposals").Evaluate(_ => false)
            : await RefreshEvaluation(s, request, ct);
        return new OperationPreview(request.ItemId, await ScopeVersion(s, request.ItemId, request.LocationId, ct), clock.GetUtcNow(), "RefreshPurchaseProposals", evaluation);
    }, ct);

    public Task<OperationPreview> ExplainConversion(ProposalConversion request, CancellationToken ct = default) => Run(false, async s =>
    {
        ValidateConversion(request);
        await Read(request.ItemId, request.LocationId, ct);
        foreach (var row in request.Selections) await Require("ReadPurchaseProposal", row.ProposalId, ct);
        var permitted = await ConversionAllowed(request, ct);
        var facts = permitted ? await ConversionFacts(s, request, ct) : null;
        var evaluation = facts?.Evaluation ?? Graph("ConvertPurchaseProposals").Evaluate(_ => false);
        return new OperationPreview(request.ItemId, await ScopeVersion(s, request.ItemId, request.LocationId, ct), clock.GetUtcNow(), "ConvertPurchaseProposals", evaluation)
        { RelatedVersions = facts?.Proposals.ToDictionary(r => r.Key, r => r.Value.Version) ?? new Dictionary<Guid, Guid>() };
    }, ct);

    public Task<ProposalResult> Refresh(ProposalRefresh request, CancellationToken ct = default) => Run(true, async s =>
    {
        Validate(request.ItemId, request.LocationId, request.PlanningDate); Command(request.CommandId);
        await Read(request.ItemId, request.LocationId, ct);
        await RequireScope("RefreshPurchaseProposals", request.ItemId, request.LocationId, ct);
        var canonical = Json(request);
        if (await Previous(s, request.CommandId, "RefreshPurchaseProposals", canonical, ct) is { } previous) return previous;
        await Touch(s, request.ItemId, request.LocationId, ct);
        var plan = await Plan(s, request.ItemId, request.LocationId, request.PlanningDate, ct);
        Ready(Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.LocationId, ct)));
        var old = await s.Db.Proposals.Where(p => p.ItemId == request.ItemId && p.LocationId == request.LocationId && !p.Superseded).ToListAsync(ct);
        foreach (var p in old) p.Supersede(request.CommandId);
        var proposals = plan.Calculation.Demand.Where(d => d.Shortage > 0).GroupBy(d => d.EffectiveNeedDate).Select(g =>
            new PurchaseProposal(request.ItemId, request.LocationId, g.Key, g.Sum(d => d.Shortage), request.CommandId,
                Json(g.Select(d => new ProposalCoverage(d.Demand.OrderId, d.Demand.LineId, d.Shortage)).ToArray()), Json(plan))).ToArray();
        var evaluation = Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, true);
        var result = new ProposalResult(request.CommandId, evaluation, proposals.Select(p => p.Id).ToArray());
        Record(s, request.CommandId, request.ItemId, request.LocationId, "RefreshPurchaseProposals", canonical, plan, result);
        s.Db.Proposals.AddRange(proposals);
        await s.Db.SaveChangesAsync(ct);
        return result;
    }, ct);

    public Task<ProposalResult> Convert(ProposalConversion request, CancellationToken ct = default) => Run(true, async s =>
    {
        ValidateConversion(request); Command(request.CommandId);
        await Read(request.ItemId, request.LocationId, ct);
        await RequireScope("ConvertPurchaseProposals", request.ItemId, request.LocationId, ct);
        foreach (var row in request.Selections)
        {
            await Require("ReadPurchaseProposal", row.ProposalId, ct);
            await Require("ConvertPurchaseProposal", row.ProposalId, ct);
        }
        await Require("ReadVendor", request.VendorId, ct);
        await Require("CreatePurchaseOrder", request.VendorId, ct);
        await Require("AddPurchaseOrderLine", request.CommandId, ct);
        await Require("SchedulePurchaseOrderLine", request.CommandId, ct);
        var ordered = request with { Selections = request.Selections.OrderBy(r => r.ProposalId).ToArray() };
        var canonical = Json(new { ordered.CommandId, ordered.ItemId, ordered.LocationId, ordered.PlanningDate, ordered.VendorId,
            ordered.OrderDate, Selections = ordered.Selections.Select(r => new { r.ProposalId, r.Version,
                Quantity = Number(r.Quantity), UnitCost = Number(r.UnitCost) }).ToArray() });
        if (await Previous(s, request.CommandId, "ConvertPurchaseProposals", canonical, ct) is { } previous)
        {
            if (previous.PurchaseOrderId is { } order) await Require("ReadPurchaseOrder", order, ct);
            return previous;
        }
        await Touch(s, request.ItemId, request.LocationId, ct);
        var facts = await ConversionFacts(s, ordered, ct);
        Ready(facts.Evaluation);
        // Compatible proposals share one PO, and equal need-date/cost selections share a PO line.
        var groups = ordered.Selections.GroupBy(r => (facts.Proposals[r.ProposalId].NeedDate, r.UnitCost)).ToArray();
        var drafts = groups.Select(g => new ProposalDraftLine(request.ItemId, request.LocationId,
            g.Key.NeedDate, g.Sum(r => r.Quantity), g.Key.UnitCost)).ToArray();
        var purchasing = new PurchasingAccounting(source, new(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty), clock, actor, authorizer);
        var po = await purchasing.CreateProposalDraftInTransaction(s.Connection, s.Transaction, request.CommandId, request.VendorId,
            request.OrderDate, drafts, new { ProposalCommand = request.CommandId, Selections = ordered.Selections, facts.Plan }, ct);
        var poLines = po.Lines.OrderBy(l => l.LineNumber).ToArray();
        for (var i = 0; i < groups.Length; i++)
            foreach (var selected in groups[i])
            {
                facts.Proposals[selected.ProposalId].Convert(selected.Quantity);
                s.Db.Allocations.Add(new ProposalAllocation(selected.ProposalId, request.CommandId, po.Id, poLines[i].Id,
                    selected.Quantity, Json(facts.Coverage[selected.ProposalId])));
            }
        var result = new ProposalResult(request.CommandId, facts.Evaluation, ordered.Selections.Select(r => r.ProposalId).ToArray(), po.Id);
        Record(s, request.CommandId, request.ItemId, request.LocationId, "ConvertPurchaseProposals", canonical, facts.Plan, result);
        await s.Db.SaveChangesAsync(ct);
        return result;
    }, ct);

    private async Task<DecisionEvaluation> RefreshEvaluation(Session s, ProposalRefresh request, CancellationToken ct)
    {
        var plan = await Plan(s, request.ItemId, request.LocationId, request.PlanningDate, ct);
        return Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.LocationId, ct));
    }
    private sealed record ConversionState(ProposalPlan Plan, DecisionEvaluation Evaluation,
        Dictionary<Guid, PurchaseProposal> Proposals, Dictionary<Guid, ProposalCoverage[]> Coverage);
    private async Task<ConversionState> ConversionFacts(Session s, ProposalConversion request, CancellationToken ct)
    {
        await Require("ReadVendor", request.VendorId, ct);
        var plan = await Plan(s, request.ItemId, request.LocationId, request.PlanningDate, ct);
        var ids = request.Selections.Select(r => r.ProposalId).ToArray();
        var proposals = await s.Db.Proposals.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var prior = await s.Db.Allocations.Where(a => ids.Contains(a.ProposalId)).ToListAsync(ct);
        var current = plan.Calculation.Demand.ToDictionary(d => d.Demand.LineId, d => d.Shortage);
        var coverage = new Dictionary<Guid, ProposalCoverage[]>();
        var valid = true;
        foreach (var selected in request.Selections)
        {
            if (!proposals.TryGetValue(selected.ProposalId, out var proposal)
                || proposal.ItemId != request.ItemId || proposal.LocationId != request.LocationId
                || proposal.Version != selected.Version || proposal.Remaining < selected.Quantity
                || proposal.NeedDate < request.PlanningDate || proposal.NeedDate < request.OrderDate)
            { valid = false; continue; }
            var used = prior.Where(a => a.ProposalId == proposal.Id).SelectMany(a => JsonSerializer.Deserialize<ProposalCoverage[]>(a.CoverageJson)!)
                .GroupBy(c => c.LineId).ToDictionary(g => g.Key, g => g.Sum(c => c.Quantity));
            var remaining = selected.Quantity;
            var rows = new List<ProposalCoverage>();
            foreach (var link in proposal.Coverage())
            {
                // Recheck dates as well as quantities; rescheduled demand cannot silently retain old buying dates.
                var demand = plan.Calculation.Demand.SingleOrDefault(d => d.Demand.LineId == link.LineId);
                if (demand is null || demand.EffectiveNeedDate != proposal.NeedDate) continue;
                var take = Math.Min(remaining, Math.Min(link.Quantity - used.GetValueOrDefault(link.LineId), current.GetValueOrDefault(link.LineId)));
                if (take <= 0) continue;
                rows.Add(link with { Quantity = take }); current[link.LineId] -= take; remaining -= take;
            }
            if (remaining != 0) valid = false;
            coverage[selected.ProposalId] = rows.ToArray();
        }
        var evaluation = Evaluate("ConvertPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.LocationId, ct),
            plan.Snapshot.Suppliers.Any(v => v.VendorId == request.VendorId), valid);
        return new(plan, evaluation, proposals, coverage);
    }

    private async Task<ProposalPlan> Plan(Session s, Guid item, Guid location, DateOnly date, CancellationToken ct)
    {
        Validate(item, location, date);
        var snapshot = await new PlanningOperations(source, clock, authorizer).PreviewInTransaction(s.Connection, s.Transaction, item, location, date, ct);
        // Count linked draft quantities as intent, not real incoming stock. Rejected/cancelled intent releases coverage.
        // Follow current schedules across locations as well: moving linked intent must not make it
        // disappear from its new destination's netting while still warning the original scope.
        var origins = await (from a in s.Db.Allocations join p in s.Db.Proposals on a.ProposalId equals p.Id
            where p.ItemId == item select new { a.PurchaseOrderLineId, p.LocationId }).Distinct().ToArrayAsync(ct);
        var linked = origins.Select(a => a.PurchaseOrderLineId).Distinct().ToArray();
        var lines = await s.Purchasing.PurchaseOrderLines.AsNoTracking().Where(l => linked.Contains(l.Id)).ToListAsync(ct);
        var orderIds = lines.Select(l => l.PurchaseOrderId).ToArray();
        var orders = await s.Purchasing.PurchaseOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        var schedules = await s.Purchasing.LineSchedules.AsNoTracking().Where(l => linked.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var supply = snapshot.Supply.ToList();
        var issues = snapshot.Issues.ToList();
        foreach (var line in lines)
        {
            await Require("ReadPurchaseOrder", line.PurchaseOrderId, ct);
            if (orders[line.PurchaseOrderId].Status != PurchaseOrderStatus.Draft) continue;
            var originalScope = origins.Any(a => a.PurchaseOrderLineId == line.Id && a.LocationId == location);
            if (!schedules.TryGetValue(line.Id, out var schedule) || schedule.LocationId != location)
            {
                if (originalScope) issues.Add(new("UnresolvedDraftIntent", line.PurchaseOrderId, line.Id, line.Quantity,
                    "Converted draft intent is moved or unscheduled; review it before recommending more purchases."));
                continue;
            }
            if (schedule.ExpectedDate < date)
            {
                issues.Add(new("UnresolvedDraftIntent", line.PurchaseOrderId, line.Id, line.Quantity,
                    "Converted draft intent is overdue; review it before recommending more purchases."));
                continue;
            }
            supply.Add(new("DraftPurchaseIntent", line.Id, orders[line.PurchaseOrderId].Version, schedule.Version, schedule.ExpectedDate, line.Quantity));
        }
        snapshot = snapshot with { Issues = issues };
        var calculation = ShortagePolicy.Calculate(date, snapshot.Calculation.Demand.Select(d => d.Demand).ToArray(), supply, snapshot.Suppliers);
        var exceptions = calculation.UnusedSupply.Where(u => u.Remaining > 0 && u.Supply.Kind != "OnHand")
            .Select(u => new ProposalException("ExcessBuyingIntent", u.Supply.SourceId, u.Remaining,
                "Incoming PO or pending draft intent exceeds current demand coverage. Buyer review required; no PO was changed.")).ToArray();
        return new(snapshot, calculation, exceptions);
    }

    private async Task AuthorizeEvidence(Session s, IEnumerable<string> evidence, CancellationToken ct)
    {
        var plans = evidence.Select(json => JsonSerializer.Deserialize<ProposalPlan>(json)!).ToArray();
        foreach (var plan in plans)
        {
            await RequireScope("ReadStock", plan.Snapshot.ItemId, plan.Snapshot.LocationId, ct);
            await Require("ReadSupplierItems", plan.Snapshot.ItemId, ct);
        }
        foreach (var id in plans.SelectMany(p => p.Snapshot.Calculation.Demand).Select(d => d.Demand.OrderId)
            .Concat(plans.SelectMany(p => p.Snapshot.Issues).Where(i => i.Code is "UnscheduledDemand" or "ClosedOrderHasDemand").Select(i => i.DocumentId)).Distinct())
            await Require("ReadOrder", id, ct);
        foreach (var id in plans.SelectMany(p => p.Snapshot.Suppliers).Select(v => v.VendorId).Distinct()) await Require("ReadVendor", id, ct);
        var lineIds = plans.SelectMany(p => p.Calculation.UnusedSupply).Select(u => u.Supply)
            .Where(p => p.Kind is "PurchaseOrderLine" or "DraftPurchaseIntent").Select(p => p.SourceId).Distinct().ToArray();
        var orders = await s.Purchasing.PurchaseOrderLines.Where(l => lineIds.Contains(l.Id)).Select(l => l.PurchaseOrderId).Distinct().ToArrayAsync(ct);
        foreach (var id in orders.Concat(plans.SelectMany(p => p.Snapshot.Issues)
            .Where(i => i.Code is "UnscheduledSupply" or "UnavailableIncomingSupply" or "UnresolvedDraftIntent").Select(i => i.DocumentId)).Distinct())
            await Require("ReadPurchaseOrder", id, ct);
    }
    private static async Task<Guid> ScopeVersion(Session s, Guid item, Guid location, CancellationToken ct) =>
        await s.Db.Scopes.AsNoTracking().Where(p => p.ItemId == item && p.LocationId == location).Select(p => p.Version).SingleOrDefaultAsync(ct);

    private static DecisionEvaluation Evaluate(string verb, bool complete, bool location, bool supplier = true, bool current = true) =>
        Graph(verb).Evaluate(id => id switch { "permitted" => true, "complete" => complete, "location" => location,
            "supplier" => supplier, "current" => current, _ => throw new InvalidOperationException("Unknown proposal decision.") });
    private static void Ready(DecisionEvaluation evaluation)
    {
        if (evaluation.Outcome is "blocked" or "denied") throw new OperationBlockedException(evaluation.GraphId!, evaluation);
    }
    private static void Validate(Guid item, Guid location, DateOnly date)
    {
        if (item == Guid.Empty || location == Guid.Empty || date == default) throw new ArgumentException("Item, location and planning date are required.");
    }
    private static void Command(Guid id) { if (id == Guid.Empty) throw new ArgumentException("A stable command UUID is required."); }
    private static void ValidateConversion(ProposalConversion r)
    {
        Validate(r.ItemId, r.LocationId, r.PlanningDate);
        if (r.VendorId == Guid.Empty || r.OrderDate == default || r.Selections is null || r.Selections.Count is < 1 or > 100
            || r.Selections.Select(s => s?.ProposalId).Distinct().Count() != r.Selections.Count
            || r.Selections.Any(s => s is null || s.ProposalId == Guid.Empty || s.Version == Guid.Empty || s.Quantity <= 0
                || s.Quantity > 999999999999999.9999m || decimal.Round(s.Quantity, 4) != s.Quantity
                || s.UnitCost < 0 || s.UnitCost > 999999999999999.9999m || decimal.Round(s.UnitCost, 4) != s.UnitCost))
            throw new ArgumentException("Select 1–100 distinct versioned proposals with positive quantities and explicit nonnegative costs (four decimals).");
    }
    private async Task<bool> ConversionAllowed(ProposalConversion r, CancellationToken ct)
    {
        if (!await Allowed("ConvertPurchaseProposals", r.ItemId, r.LocationId, ct)
            || !await authorizer.IsAllowed("CreatePurchaseOrder", r.VendorId, ct)
            || !await authorizer.IsAllowed("AddPurchaseOrderLine", r.CommandId, ct)
            || !await authorizer.IsAllowed("SchedulePurchaseOrderLine", r.CommandId, ct)) return false;
        foreach (var row in r.Selections) if (!await authorizer.IsAllowed("ConvertPurchaseProposal", row.ProposalId, ct)) return false;
        return true;
    }
    private async Task Read(Guid item, Guid location, CancellationToken ct) { await RequireScope("ReadPlanning", item, location, ct); }
    private async Task<bool> Allowed(string verb, Guid item, Guid location, CancellationToken ct) =>
        await authorizer.IsAllowed(verb, item, ct) && await authorizer.IsAllowed(verb, location, ct);
    private async Task RequireScope(string verb, Guid item, Guid location, CancellationToken ct)
    { await Require(verb, item, ct); await Require(verb, location, ct); }
    private async Task Require(string verb, Guid id, CancellationToken ct)
    { if (!await authorizer.IsAllowed(verb, id, ct)) throw new UnauthorizedAccessException("Purchase proposal access denied."); }
    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200
        ? actor.ActorId : throw new InvalidOperationException("A valid audit actor is required.");
    private static string Json(object value) => JsonSerializer.Serialize(value);
    private static string Number(decimal value) => value.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);
    private async Task<ProposalResult?> Previous(Session s, Guid id, string verb, string request, CancellationToken ct)
    {
        var old = await s.Db.Operations.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (old is null) return null;
        if (old.Operation != verb || old.Request != request || old.Actor != Actor()) throw new InvalidOperationException("Command UUID belongs to another request or actor.");
        return old.Result();
    }
    private void Record(Session s, Guid id, Guid item, Guid location, string verb, string request, object evidence, ProposalResult result) =>
        s.Db.Operations.Add(new ProposalOperation(id, item, location, verb, Actor(), request, Json(evidence), result));
    private static Task<bool> Active(Session s, Guid id, CancellationToken ct) => s.Locations.Locations.AnyAsync(l => l.Id == id && l.IsActive, ct);
    private static async Task Touch(Session s, Guid item, Guid location, CancellationToken ct)
    {
        var scope = await s.Db.Scopes.SingleOrDefaultAsync(p => p.ItemId == item && p.LocationId == location, ct);
        if (scope is null) s.Db.Scopes.Add(new ProposalScope(item, location));
        else scope.Version = Guid.NewGuid();
        await s.Db.SaveChangesAsync(ct); // Forces concurrent refresh/conversion to retry with a fresh snapshot.
    }
    private async Task<T> Run<T>(bool write, Func<Session, Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(write ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead, ct);
            if (!write)
            {
                await using var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction);
                await readOnly.ExecuteNonQueryAsync(ct);
            }
            await using var s = await Session.Open(connection, transaction, new AuditingSaveChangesInterceptor(clock, actor), write, ct);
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
        internal required NpgsqlTransaction Transaction { get; init; }
        internal required PlanningDbContext Db { get; init; }
        internal required PurchasingDbContext Purchasing { get; init; }
        internal required LocationsDbContext Locations { get; init; }
        internal static async Task<Session> Open(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit, bool write, CancellationToken ct)
        {
            DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseNpgsql(connection).AddInterceptors(audit).Options;
            var s = new Session { Connection = connection, Transaction = transaction, Db = new(Options<PlanningDbContext>()) { Workflow = write },
                Purchasing = new(Options<PurchasingDbContext>()), Locations = new(Options<LocationsDbContext>()) };
            try
            {
                foreach (var db in new DbContext[] { s.Db, s.Purchasing, s.Locations }) await db.Database.UseTransactionAsync(transaction, ct);
                return s;
            }
            catch { await s.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Purchasing.DisposeAsync(); await Locations.DisposeAsync(); }
    }
}
