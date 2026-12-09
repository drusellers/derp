using System.Data;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using DERP.Warehouse;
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
            "RefreshPurchaseProposals" => new[] { ("complete", "Planning inputs are complete?"), ("warehouse", "Receiving warehouse is active?") },
            "ConvertPurchaseProposals" => new[] { ("complete", "Planning inputs are complete?"), ("warehouse", "Receiving warehouse is active?"),
                ("supplier", "Buyer selected an eligible supplier?"), ("current", "Selected versions and quantities still cover current demand?") },
            _ => throw new ArgumentException("Unknown proposal operation.")
        };
        var outcome = verb == "RefreshPurchaseProposals" ? "refreshed" : "converted";
        return new(verb, version, "permitted", new[] { new DecisionNode("permitted", "Actor may perform this operation?", gates[0].Item1, "denied") }
            .Concat(gates.Select((g, i) => new DecisionNode(g.Item1, g.Item2, i + 1 == gates.Length ? outcome : gates[i + 1].Item1, "blocked"))).ToArray(),
            [new(outcome, outcome), new("blocked", "Resolve changed or incomplete planning facts"), new("denied", "Permission denied")]);
    }

    public Task<ProposalPlan> Preview(Guid item, Guid warehouse, DateOnly date, CancellationToken ct = default) =>
        Run(false, s => Plan(s, item, warehouse, date, ct), ct);

    public Task<IReadOnlyList<PurchaseProposal>> List(Guid item, Guid warehouse, bool includeSuperseded = false,
        int limit = 100, int offset = 0, CancellationToken ct = default) => Run<IReadOnlyList<PurchaseProposal>>(false, async s =>
    {
        await Read(item, warehouse, ct);
        if (limit is < 1 or > 1000 || offset < 0) throw new ArgumentException("Limit must be 1–1000; offset cannot be negative.");
        if (item == Guid.Empty || warehouse == Guid.Empty) throw new ArgumentException("Item and warehouse are required.");
        var rows = await s.Db.Proposals.AsNoTracking().Where(p => p.ItemId == item && p.WarehouseId == warehouse && (includeSuperseded || !p.Superseded))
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
                await Read(row.ItemId, row.WarehouseId, ct);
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
        await Read(proposal.ItemId, proposal.WarehouseId, ct);
        var links = await s.Db.Allocations.AsNoTracking().Where(a => a.ProposalId == id).OrderBy(a => a.Id).ToListAsync(ct);
        foreach (var order in links.Select(l => l.PurchaseOrderId).Distinct()) await Require("ReadPurchaseOrder", order, ct);
        var commands = links.Select(l => l.CommandId).Append(proposal.RefreshId).Concat(proposal.SupersededById is { } superseding ? new[] { superseding } : []).ToArray();
        var history = await s.Db.Operations.AsNoTracking().Where(o => commands.Contains(o.Id)).OrderBy(o => o.Sequence).ToListAsync(ct);
        await AuthorizeEvidence(s, history.Select(h => h.EvidenceJson).Append(proposal.EvidenceJson), ct);
        var notices = s.Db.StockChanges.AsNoTracking().Where(n => n.ItemId == proposal.ItemId && n.WarehouseId == proposal.WarehouseId);
        var stockChanges = new ProposalStockChangeSummary(await notices.LongCountAsync(ct), await notices.LongCountAsync(n => n.ObservedByRefreshId == null, ct),
            await notices.OrderByDescending(n => n.RecordedAt).ThenBy(n => n.Id).Take(100).ToArrayAsync(ct));
        return new ProposalDetail(proposal, links, history) { StockChanges = stockChanges };
    }, ct);

    public Task<OperationPreview> ExplainRefresh(ProposalRefresh request, CancellationToken ct = default) => Run(false, async s =>
    {
        Validate(request.ItemId, request.WarehouseId, request.PlanningDate);
        await Read(request.ItemId, request.WarehouseId, ct);
        var permitted = await Allowed("RefreshPurchaseProposals", request.ItemId, request.WarehouseId, ct);
        var evaluation = !permitted ? Graph("RefreshPurchaseProposals").Evaluate(_ => false)
            : await RefreshEvaluation(s, request, ct);
        return new OperationPreview(request.ItemId, await ScopeVersion(s, request.ItemId, request.WarehouseId, ct), clock.GetUtcNow(), "RefreshPurchaseProposals", evaluation);
    }, ct);

    public Task<OperationPreview> ExplainConversion(ProposalConversion request, CancellationToken ct = default) => Run(false, async s =>
    {
        ValidateConversion(request);
        await Read(request.ItemId, request.WarehouseId, ct);
        foreach (var row in request.Selections) await Require("ReadPurchaseProposal", row.ProposalId, ct);
        var permitted = await ConversionAllowed(request, ct);
        var facts = permitted ? await ConversionFacts(s, request, ct) : null;
        var evaluation = facts?.Evaluation ?? Graph("ConvertPurchaseProposals").Evaluate(_ => false);
        return new OperationPreview(request.ItemId, await ScopeVersion(s, request.ItemId, request.WarehouseId, ct), clock.GetUtcNow(), "ConvertPurchaseProposals", evaluation)
        { RelatedVersions = facts?.Proposals.ToDictionary(r => r.Key, r => r.Value.Version) ?? new Dictionary<Guid, Guid>() };
    }, ct);

    public Task<ProposalResult> Refresh(ProposalRefresh request, CancellationToken ct = default) => Run(true, async s =>
    {
        Validate(request.ItemId, request.WarehouseId, request.PlanningDate); Command(request.CommandId);
        await Read(request.ItemId, request.WarehouseId, ct);
        await RequireScope("RefreshPurchaseProposals", request.ItemId, request.WarehouseId, ct);
        var canonical = Json(request);
        if (await Previous(s, request.CommandId, "RefreshPurchaseProposals", canonical, ct) is { } previous) return previous;
        await Touch(s, request.ItemId, request.WarehouseId, ct);
        var plan = await Plan(s, request.ItemId, request.WarehouseId, request.PlanningDate, ct);
        Ready(Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.WarehouseId, ct)));
        var old = await s.Db.Proposals.Where(p => p.ItemId == request.ItemId && p.WarehouseId == request.WarehouseId && !p.Superseded).ToListAsync(ct);
        foreach (var p in old) p.Supersede(request.CommandId);
        var proposals = plan.Calculation.Demand.Where(d => d.Shortage > 0).GroupBy(d => d.EffectiveNeedDate).Select(g =>
            new PurchaseProposal(request.ItemId, request.WarehouseId, g.Key, g.Sum(d => d.Shortage), request.CommandId,
                Json(g.Select(d => new ProposalCoverage(d.Demand.OrderId, d.Demand.LineId, d.Shortage)).ToArray()), Json(plan))).ToArray();
        var evaluation = Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, true);
        var result = new ProposalResult(request.CommandId, evaluation, proposals.Select(p => p.Id).ToArray());
        Record(s, request.CommandId, request.ItemId, request.WarehouseId, "RefreshPurchaseProposals", canonical, plan, result);
        s.Db.Proposals.AddRange(proposals);
        await s.Db.SaveChangesAsync(ct);
        await ObserveStockSnapshot(s, request, ct);
        return result;
    }, ct);

    public Task<ProposalResult> Convert(ProposalConversion request, CancellationToken ct = default) => Run(true, async s =>
    {
        ValidateConversion(request); Command(request.CommandId);
        await Read(request.ItemId, request.WarehouseId, ct);
        await RequireScope("ConvertPurchaseProposals", request.ItemId, request.WarehouseId, ct);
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
        var canonical = Json(new { ordered.CommandId, ordered.ItemId, ordered.WarehouseId, ordered.PlanningDate, ordered.VendorId,
            ordered.OrderDate, Selections = ordered.Selections.Select(r => new { r.ProposalId, r.Version,
                Quantity = Number(r.Quantity), UnitCost = Number(r.UnitCost) }).ToArray() });
        if (await Previous(s, request.CommandId, "ConvertPurchaseProposals", canonical, ct) is { } previous)
        {
            if (previous.PurchaseOrderId is { } order) await Require("ReadPurchaseOrder", order, ct);
            return previous;
        }
        await Touch(s, request.ItemId, request.WarehouseId, ct);
        var facts = await ConversionFacts(s, ordered, ct);
        Ready(facts.Evaluation);
        // Compatible proposals share one PO, and equal need-date/cost selections share a PO line.
        var groups = ordered.Selections.GroupBy(r => (facts.Proposals[r.ProposalId].NeedDate, r.UnitCost)).ToArray();
        var drafts = groups.Select(g => new ProposalDraftLine(request.ItemId, request.WarehouseId,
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
        Record(s, request.CommandId, request.ItemId, request.WarehouseId, "ConvertPurchaseProposals", canonical, facts.Plan, result);
        await s.Db.SaveChangesAsync(ct);
        return result;
    }, ct);

    private async Task<DecisionEvaluation> RefreshEvaluation(Session s, ProposalRefresh request, CancellationToken ct)
    {
        var plan = await Plan(s, request.ItemId, request.WarehouseId, request.PlanningDate, ct);
        return Evaluate("RefreshPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.WarehouseId, ct));
    }
    private sealed record ConversionState(ProposalPlan Plan, DecisionEvaluation Evaluation,
        Dictionary<Guid, PurchaseProposal> Proposals, Dictionary<Guid, ProposalCoverage[]> Coverage);
    private async Task<ConversionState> ConversionFacts(Session s, ProposalConversion request, CancellationToken ct)
    {
        await Require("ReadVendor", request.VendorId, ct);
        var plan = await Plan(s, request.ItemId, request.WarehouseId, request.PlanningDate, ct);
        var ids = request.Selections.Select(r => r.ProposalId).ToArray();
        var proposals = await s.Db.Proposals.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var prior = await s.Db.Allocations.Where(a => ids.Contains(a.ProposalId)).ToListAsync(ct);
        var current = plan.Calculation.Demand.ToDictionary(d => d.Demand.LineId, d => d.Shortage);
        var coverage = new Dictionary<Guid, ProposalCoverage[]>();
        var valid = true;
        foreach (var selected in request.Selections)
        {
            if (!proposals.TryGetValue(selected.ProposalId, out var proposal)
                || proposal.ItemId != request.ItemId || proposal.WarehouseId != request.WarehouseId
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
        var evaluation = Evaluate("ConvertPurchaseProposals", plan.Snapshot.IsComplete, await Active(s, request.WarehouseId, ct),
            plan.Snapshot.Suppliers.Any(v => v.VendorId == request.VendorId), valid);
        return new(plan, evaluation, proposals, coverage);
    }

    private async Task<ProposalPlan> Plan(Session s, Guid item, Guid warehouse, DateOnly date, CancellationToken ct)
    {
        Validate(item, warehouse, date);
        var scope = new PlanningScope(item, warehouse);
        var facts = await new PlanningFactReader(s.Connection, s.Transaction, authorizer)
            .Read([scope], date, clock.GetUtcNow(), true, ct);
        return facts[scope].Plan;
    }

    private async Task AuthorizeEvidence(Session s, IEnumerable<string> evidence, CancellationToken ct)
    {
        var plans = evidence.Select(json => JsonSerializer.Deserialize<ProposalPlan>(json)!).ToArray();
        foreach (var plan in plans)
        {
            await RequireScope("ReadStock", plan.Snapshot.ItemId, plan.Snapshot.WarehouseId, ct);
            await Require("ReadSupplierItems", plan.Snapshot.ItemId, ct);
        }
        foreach (var id in plans.SelectMany(p => p.Snapshot.Calculation.Demand).Select(d => d.Demand.OrderId)
            .Concat(plans.SelectMany(p => p.Snapshot.Issues).Where(i => i.Code is "UnscheduledDemand" or "ClosedOrderHasDemand").Select(i => i.DocumentId)).Distinct())
            await Require("ReadOrder", id, ct);
        foreach (var id in plans.SelectMany(p => p.Snapshot.Suppliers).Select(v => v.VendorId).Distinct()) await Require("ReadVendor", id, ct);
        var lineIds = plans.SelectMany(p => p.Calculation.UnusedSupply).Select(u => u.Supply)
            .Where(p => p.Kind is PlanningSupplyKind.PurchaseOrderLine or PlanningSupplyKind.DraftPurchaseIntent).Select(p => p.SourceId).Distinct().ToArray();
        var orders = await s.Purchasing.PurchaseOrderLines.Where(l => lineIds.Contains(l.Id)).Select(l => l.PurchaseOrderId).Distinct().ToArrayAsync(ct);
        foreach (var id in orders.Concat(plans.SelectMany(p => p.Snapshot.Issues)
            .Where(i => i.Code is "UnscheduledSupply" or "UnavailableIncomingSupply" or "UnresolvedDraftIntent").Select(i => i.DocumentId)).Distinct())
            await Require("ReadPurchaseOrder", id, ct);
    }
    private static async Task<Guid> ScopeVersion(Session s, Guid item, Guid warehouse, CancellationToken ct) =>
        await s.Db.Scopes.AsNoTracking().Where(p => p.ItemId == item && p.WarehouseId == warehouse).Select(p => p.Version).SingleOrDefaultAsync(ct);

    private static DecisionEvaluation Evaluate(string verb, bool complete, bool warehouse, bool supplier = true, bool current = true) =>
        Graph(verb).Evaluate(id => id switch { "permitted" => true, "complete" => complete, "warehouse" => warehouse,
            "supplier" => supplier, "current" => current, _ => throw new InvalidOperationException("Unknown proposal decision.") });
    private static void Ready(DecisionEvaluation evaluation)
    {
        if (evaluation.Outcome is "blocked" or "denied") throw new OperationBlockedException(evaluation.GraphId!, evaluation);
    }
    private static void Validate(Guid item, Guid warehouse, DateOnly date)
    {
        if (item == Guid.Empty || warehouse == Guid.Empty || date == default) throw new ArgumentException("Item, warehouse and planning date are required.");
    }
    private static void Command(Guid id) { if (id == Guid.Empty) throw new ArgumentException("A stable command UUID is required."); }
    private static void ValidateConversion(ProposalConversion r)
    {
        Validate(r.ItemId, r.WarehouseId, r.PlanningDate);
        if (r.VendorId == Guid.Empty || r.OrderDate == default || r.Selections is null || r.Selections.Count is < 1 or > 100
            || r.Selections.Select(s => s?.ProposalId).Distinct().Count() != r.Selections.Count
            || r.Selections.Any(s => s is null || s.ProposalId == Guid.Empty || s.Version == Guid.Empty || s.Quantity <= 0
                || s.Quantity > 999999999999999.9999m || decimal.Round(s.Quantity, 4) != s.Quantity
                || s.UnitCost < 0 || s.UnitCost > 999999999999999.9999m || decimal.Round(s.UnitCost, 4) != s.UnitCost))
            throw new ArgumentException("Select 1–100 distinct versioned proposals with positive quantities and explicit nonnegative costs (four decimals).");
    }
    private async Task<bool> ConversionAllowed(ProposalConversion r, CancellationToken ct)
    {
        if (!await Allowed("ConvertPurchaseProposals", r.ItemId, r.WarehouseId, ct)
            || !await authorizer.IsAllowed("CreatePurchaseOrder", r.VendorId, ct)
            || !await authorizer.IsAllowed("AddPurchaseOrderLine", r.CommandId, ct)
            || !await authorizer.IsAllowed("SchedulePurchaseOrderLine", r.CommandId, ct)) return false;
        foreach (var row in r.Selections) if (!await authorizer.IsAllowed("ConvertPurchaseProposal", row.ProposalId, ct)) return false;
        return true;
    }
    private async Task Read(Guid item, Guid warehouse, CancellationToken ct) { await RequireScope("ReadPlanning", item, warehouse, ct); }
    private async Task<bool> Allowed(string verb, Guid item, Guid warehouse, CancellationToken ct) =>
        await authorizer.IsAllowed(verb, item, ct) && await authorizer.IsAllowed(verb, warehouse, ct);
    private async Task RequireScope(string verb, Guid item, Guid warehouse, CancellationToken ct)
    { await Require(verb, item, ct); await Require(verb, warehouse, ct); }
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
    private void Record(Session s, Guid id, Guid item, Guid warehouse, string verb, string request, object evidence, ProposalResult result) =>
        s.Db.Operations.Add(new ProposalOperation(id, item, warehouse, verb, Actor(), request, Json(evidence), result));
    private static Task<bool> Active(Session s, Guid id, CancellationToken ct) => s.Warehouses.Warehouses.AnyAsync(l => l.Id == id && l.IsActive, ct);
    private static async Task Touch(Session s, Guid item, Guid warehouse, CancellationToken ct)
    {
        await using (var exists = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM inventory.items WHERE id=@item) AND EXISTS(SELECT 1 FROM warehouse.warehouses WHERE id=@warehouse)", s.Connection, s.Transaction))
        {
            exists.Parameters.AddWithValue("item", item); exists.Parameters.AddWithValue("warehouse", warehouse);
            if (!(bool)(await exists.ExecuteScalarAsync(ct))!) throw new KeyNotFoundException("Item or warehouse was not found.");
        }
        var scope = await s.Db.Scopes.SingleOrDefaultAsync(p => p.ItemId == item && p.WarehouseId == warehouse, ct);
        if (scope is null) s.Db.Scopes.Add(new ProposalScope(item, warehouse));
        else scope.Version = Guid.NewGuid();
        await s.Db.SaveChangesAsync(ct); // Forces concurrent refresh/conversion to retry with a fresh snapshot.
    }
    private static async Task ObserveStockSnapshot(Session s, ProposalRefresh request, CancellationToken ct)
    {
        // SERIALIZABLE retains the snapshot used by Plan, not a timestamp approximation of commit order.
        await using var snapshot = new NpgsqlCommand("SELECT pg_current_snapshot()::text", s.Connection, s.Transaction);
        var observed = (string)(await snapshot.ExecuteScalarAsync(ct))!;
        var scope = await s.Db.Scopes.SingleAsync(p => p.ItemId == request.ItemId && p.WarehouseId == request.WarehouseId, ct);
        scope.Observe(request.CommandId, observed); await s.Db.SaveChangesAsync(ct);
        await using var acknowledge = new NpgsqlCommand("""
            UPDATE planning.stock_change_notices n SET observed_by_refresh_id = @refresh, observed_at = clock_timestamp()
            FROM events.event e WHERE n.scope_id = @scope AND n.event_id = e.id AND n.observed_by_refresh_id IS NULL
              AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL
              AND pg_visible_in_snapshot(e.published_transaction, @snapshot::pg_snapshot)
            """, s.Connection, s.Transaction);
        acknowledge.Parameters.AddWithValue("refresh", request.CommandId); acknowledge.Parameters.AddWithValue("scope", scope.Id);
        acknowledge.Parameters.AddWithValue("snapshot", observed); await acknowledge.ExecuteNonQueryAsync(ct);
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
        internal required WarehouseDbContext Warehouses { get; init; }
        internal static async Task<Session> Open(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit, bool write, CancellationToken ct)
        {
            DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseNpgsql(connection).AddInterceptors(audit).Options;
            var s = new Session { Connection = connection, Transaction = transaction, Db = new(Options<PlanningDbContext>()) { Workflow = write },
                Purchasing = new(Options<PurchasingDbContext>()), Warehouses = new(Options<WarehouseDbContext>()) };
            try
            {
                foreach (var db in new DbContext[] { s.Db, s.Purchasing, s.Warehouses }) await db.Database.UseTransactionAsync(transaction, ct);
                return s;
            }
            catch { await s.DisposeAsync(); throw; }
        }
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Purchasing.DisposeAsync(); await Warehouses.DisposeAsync(); }
    }
}
