using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.ModuleDeclarations;
using DERP.Data;
using DERP.OrderToCash;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.WarehouseManagement;

public sealed record WorkAllocation(Guid GrantId, decimal Quantity);
public sealed record WarehouseExecutionDetail(OutboundShipment Shipment, PickTicket? PickTicket,
    IReadOnlyList<OutstandingAllocation> Allocations, IReadOnlyList<PickConfirmation> Confirmations);
public sealed record OutboundQueueItem(Guid Id, string Number, Guid OrderId, OutboundStatus Status, Guid Version);
public sealed record WarehouseWorkItem(Guid TicketId, Guid ShipmentId, Guid OrderId, Guid WarehouseId,
    string? AssignedTo, PickWorkStatus Status, Guid Version);

/// <summary>Owns outbound execution. Stock owns quantities; Sales retains the immutable dispatch result.</summary>
public sealed class WarehouseExecutionOperations(NpgsqlDataSource source, ICurrentActor actor,
    TimeProvider time, IOperationAuthorizer authorizer, SalesAccounting sales, DERP.Abstractions.Events.IEventPublisherFactory? eventPublishers = null)
{
    private static readonly DecisionGraph ExecutionGraph = new("WarehouseExecution", 1, "valid",
        [new DecisionNode("valid", "Have the warehouse execution rules passed?", "completed", "blocked")],
        [new DecisionOutcome("completed", "Complete warehouse operation"), new DecisionOutcome("blocked", "Blocked")]);

    public Task<OutboundShipment> Create(Guid commandId, Guid shipmentId, Guid orderId, Guid warehouseId,
        IReadOnlyList<WorkAllocation> allocations, bool picking, bool packing, Guid? stagingBinId,
        CancellationToken ct = default)
    {
        if (shipmentId == Guid.Empty) throw new ArgumentException("A shipment UUID is required.");
        ArgumentNullException.ThrowIfNull(allocations);
        var selected = allocations.OrderBy(a => a.GrantId).ToArray();
        if (selected.Length is 0 or > 200 || selected.Select(a => a.GrantId).Distinct().Count() != selected.Length)
            throw new ArgumentException("Select 1–200 allocations, each once.");
        foreach (var a in selected) AllocationPolicy.RequireQuantity(a.Quantity);
        var request = JsonSerializer.Serialize(new { shipmentId, orderId, warehouseId, Allocations = selected.Select(a => new { a.GrantId, Quantity = Canonical(a.Quantity) }), picking, packing, stagingBinId });
        return Run(async (s, db) =>
        {
            await Require("CreateWarehouseShipment", orderId, ct);
            await Require("CreateWarehouseShipment", warehouseId, ct);
            await Fence(s, commandId, ct);
            var order = await LockOrder(s, orderId, ct);
            if (await Replay(db, commandId, shipmentId, "Create", request, ct))
            {
                var existing = await Load(db, shipmentId, ct);
                await AuthorizeShipment(existing, "CreateWarehouseShipment", ct);
                return existing;
            }
            if (await db.Shipments.AnyAsync(w => w.Id == shipmentId, ct)) throw new InvalidOperationException("Shipment UUID is already in use.");
            if (order.Status != OrderStatus.Accepted) throw new InvalidOperationException("Only accepted demand can be released to the warehouse.");
            var ids = selected.Select(a => a.GrantId).ToArray();
            var grants = await s.Warehouses.AllocationGrants.Where(g => ids.Contains(g.Id)).ToListAsync(ct);
            if (grants.Count != selected.Length || grants.Any(g => g.OrderId != orderId || g.WarehouseId != warehouseId || g.WorkId is not null))
                throw new InvalidOperationException("Select unclaimed allocations for this order and warehouse.");
            await StockAvailability.LockItems(s.Inventory, grants.Select(g => g.ItemId), ct);
            var warehouse = await s.Warehouses.Warehouses.FromSqlInterpolated(
                $"SELECT * FROM warehouse.warehouses WHERE id={warehouseId} FOR SHARE").SingleAsync(ct);
            if (!warehouse.IsActive) throw new InvalidOperationException("Activate the warehouse before creating work.");
            var pickingRequired = picking || warehouse.RequirePicking;
            var packingRequired = packing || warehouse.RequirePacking;
            if (pickingRequired)
            {
                var staging = await s.Warehouses.Bins.SingleOrDefaultAsync(b => b.Id == stagingBinId, ct);
                if (staging is null || staging.WarehouseId != warehouseId || !staging.IsActive || grants.Any(g => g.BinId == staging.Id))
                    throw new InvalidOperationException("Choose a different active staging bin in the same warehouse.");
                await Require("CreateWarehouseShipment", staging.Id, ct);
            }
            else if (stagingBinId is not null) throw new ArgumentException("Staging is used only for picking.");
            var outstanding = await s.Warehouses.OutstandingAllocations().Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id, ct);
            var shipment = new OutboundShipment(shipmentId, orderId, warehouseId, stagingBinId, pickingRequired, packingRequired);
            foreach (var a in selected)
            {
                var grant = grants.Single(g => g.Id == a.GrantId);
                await Require("AllocateWarehouseWork", grant.Id, ct);
                await Require("AllocateWarehouseWork", grant.ItemId, ct);
                await Require("AllocateWarehouseWork", grant.BinId, ct);
                if (a.Quantity > outstanding.GetValueOrDefault(a.GrantId)?.Outstanding || !outstanding.ContainsKey(a.GrantId))
                    throw new InvalidOperationException("Allocation no longer covers this work.");
                s.Warehouses.Add(new AllocationEvent(commandId, grant.Id, AllocationEventKind.Released, a.Quantity,
                    JsonSerializer.Serialize(new { WorkId = shipmentId, Action = "Claim" })));
            }
            foreach (var group in selected.GroupBy(a => { var g = grants.Single(g => g.Id == a.GrantId); return (g.OrderLineId, g.ItemId, g.BinId); }))
            {
                var quantity = group.Sum(a => a.Quantity);
                var item = await s.Inventory.Items.SingleAsync(i => i.Id == group.Key.ItemId, ct);
                shipment.AddLine(new OutboundLine(shipmentId, group.Key.OrderLineId, group.Key.ItemId, group.Key.BinId, quantity, item.Number, item.Name, item.StockingUnit));
                s.Warehouses.Add(new AllocationGrant(Guid.NewGuid(), commandId, orderId, group.Key.OrderLineId,
                    group.Key.ItemId, warehouseId, group.Key.BinId, quantity, JsonSerializer.Serialize(new { WorkId = shipmentId }), shipmentId));
            }
            db.Add(shipment);
            if (pickingRequired) db.Add(new PickTicket(shipmentId));
            await s.Warehouses.SaveAllocations(ct);
            await Record(s, db, commandId, shipment, "Create", request, ct);
            return shipment;
        }, ct);
    }

    public Task<OutboundShipment> Release(Guid commandId, Guid id, Guid version, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Release", new { }, async (_, db, shipment) =>
        { shipment.Release(); if (await Ticket(db, id, ct) is { } ticket) ticket.Release(); }, ct);

    public Task<OutboundShipment> Assign(Guid commandId, Guid id, Guid version, string worker, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Assign", new { worker }, async (_, db, shipment) =>
        {
            shipment.RequireEditable(); await Require("AssignWarehouseWork", id, ct);
            (await Ticket(db, id, ct) ?? throw new InvalidOperationException("This shipment has no pick ticket.")).Assign(worker);
        }, ct);

    public Task<OutboundShipment> Claim(Guid commandId, Guid id, Guid version, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Claim", new { }, async (_, db, shipment) =>
        {
            shipment.RequireEditable();
            var ticket = await Ticket(db, id, ct) ?? throw new InvalidOperationException("This shipment has no pick ticket.");
            if (ticket.AssignedTo is not null && ticket.AssignedTo != Actor()) throw new InvalidOperationException("This ticket is already assigned.");
            ticket.Assign(Actor());
        }, ct);

    public Task<OutboundShipment> Start(Guid commandId, Guid id, Guid version, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Start", new { }, async (_, db, shipment) =>
        {
            shipment.Start();
            if (await Ticket(db, id, ct) is { } ticket) ticket.Start(Actor());
        }, ct);

    public Task<OutboundShipment> ConfirmPick(Guid commandId, Guid id, Guid version, Guid lineId,
        Guid grantId, PickConfirmationKind kind, decimal quantity, DateOnly date, string reason, CancellationToken ct = default)
    {
        AllocationPolicy.RequireQuantity(quantity);
        if (!Enum.IsDefined(kind)) throw new ArgumentException("Unknown confirmation kind.");
        reason = Reason(reason);
        return Execute();

        async Task<OutboundShipment> Execute()
        {
            using var execution = OperationExecution.BeginOperation(WarehouseManagementModule.QualifiedKey, WarehouseManagementPublicSurface.ConfirmPickOperation);
            return await Mutate(commandId, id, version, "ConfirmPick", new { lineId, grantId, kind, Quantity = Canonical(quantity), date, reason },
                async (s, db, shipment) =>
                {
                    shipment.RequireEditable();
                    var ticket = await Ticket(db, id, ct) ?? throw new InvalidOperationException("This shipment does not require picking.");
                    if (ticket.Status != PickWorkStatus.InProgress || ticket.AssignedTo != Actor())
                        throw new InvalidOperationException("Start your assigned pick ticket before confirming work.");
                    var line = shipment.Lines.Single(l => l.Id == lineId);
                    if (date == default || date < (await s.Sales.SalesOrders.SingleAsync(o => o.Id == shipment.OrderId, ct)).OrderDate)
                        throw new ArgumentException("Confirmation date must be on or after the order date.");
                    line.Confirm(kind, quantity);
                    if (shipment.Packed(lineId) > line.Picked) throw new InvalidOperationException("Unpack the stock before unpicking it.");
                    await StockAvailability.LockItems(s.Inventory, [line.ItemId], ct);
                    var grant = await s.Warehouses.AllocationGrants.SingleAsync(g => g.Id == grantId, ct);
                    var from = kind == PickConfirmationKind.Unpick ? shipment.StagingBinId!.Value : line.SourceBinId;
                    if (grant.WorkId != id || grant.OrderLineId != line.OrderLineId || grant.ItemId != line.ItemId || grant.BinId != from)
                        throw new InvalidOperationException("Choose a matching work-owned reservation.");
                    Guid? movementId = null; Guid? relocatedId = null;
                    if (kind == PickConfirmationKind.Short)
                        await ReturnReservation(s, commandId, grant, quantity, reason, ct);
                    else
                    {
                        var to = kind == PickConfirmationKind.Unpick ? line.SourceBinId : shipment.StagingBinId!.Value;
                        var stock = new StockOperations(source, actor, time, authorizer, eventPublishers);
                        var result = await stock.MoveAllocatedInTransaction(new StockRequest(commandId, StockMovementKind.Transfer,
                            line.ItemId, from, to, quantity, date, reason), id, grantId, s.Inventory, s.Warehouses, s.Stock, ct);
                        movementId = result.Movement.Id; relocatedId = result.Grant.Id;
                    }
                    db.Add(new PickConfirmation(commandId, ticket.Id, lineId, kind, quantity, date, reason, movementId, relocatedId));
                }, ct);
        }
    }

    public Task<OutboundShipment> AddCarton(Guid commandId, Guid id, Guid version, Guid cartonId, string label, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "AddCarton", new { cartonId, label }, (_, _, shipment) =>
        {
            if (cartonId == Guid.Empty) throw new ArgumentException("A carton UUID is required.");
            shipment.AddCarton(cartonId, label); return Task.CompletedTask;
        }, ct);

    public Task<OutboundShipment> Pack(Guid commandId, Guid id, Guid version, Guid cartonId, Guid lineId, decimal quantity, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Pack", new { cartonId, lineId, Quantity = Canonical(quantity) }, (_, _, shipment) =>
        {
            shipment.RequireEditable();
            var line = shipment.Lines.Single(l => l.Id == lineId);
            shipment.Cartons.Single(c => c.Id == cartonId).SetQuantity(lineId, quantity);
            if (shipment.Packed(lineId) > line.Executable(shipment.PickingRequired))
                throw new InvalidOperationException("Carton contents exceed the confirmed quantity available to pack.");
            return Task.CompletedTask;
        }, ct);

    public Task<OutboundShipment> CloseCarton(Guid commandId, Guid id, Guid version, Guid cartonId, bool closed, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "CloseCarton", new { cartonId, closed }, (_, _, shipment) =>
        { shipment.RequireEditable(); shipment.Cartons.Single(c => c.Id == cartonId).SetClosed(closed); return Task.CompletedTask; }, ct);

    public Task<OutboundShipment> Ready(Guid commandId, Guid id, Guid version, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Ready", new { }, async (_, db, shipment) =>
        { shipment.Ready(); if (await Ticket(db, id, ct) is { } ticket) ticket.Complete(); }, ct);

    public Task<OutboundShipment> Reopen(Guid commandId, Guid id, Guid version, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Reopen", new { }, async (_, db, shipment) =>
        { shipment.Reopen(); if (await Ticket(db, id, ct) is { } ticket) ticket.Reopen(); }, ct);

    public Task<OutboundShipment> Cancel(Guid commandId, Guid id, Guid version, string reason, CancellationToken ct = default)
    {
        reason = Reason(reason);
        return Mutate(commandId, id, version, "Cancel", new { reason }, async (s, db, shipment) =>
        {
            shipment.Cancel();
            var grants = await s.Warehouses.OutstandingAllocations().Where(g => g.WorkId == id).ToListAsync(ct);
            await StockAvailability.LockItems(s.Inventory, grants.Select(g => g.ItemId), ct);
            foreach (var group in grants.GroupBy(g => (g.OrderLineId, g.ItemId, g.BinId)))
            {
                foreach (var grant in group)
                {
                    await Require("ReleaseAllocation", grant.Id, ct);
                    s.Warehouses.Add(new AllocationEvent(commandId, grant.Id, AllocationEventKind.Released, grant.Outstanding, JsonSerializer.Serialize(new { reason, WorkId = id })));
                }
                s.Warehouses.Add(new AllocationGrant(Guid.NewGuid(), commandId, shipment.OrderId, group.Key.OrderLineId,
                    group.Key.ItemId, shipment.WarehouseId, group.Key.BinId, group.Sum(g => g.Outstanding), JsonSerializer.Serialize(new { reason, WorkId = id })));
            }
            await s.Warehouses.SaveAllocations(ct);
            if (await Ticket(db, id, ct) is { } ticket) ticket.Cancel();
        }, ct);
    }

    public Task<OutboundShipment> Dispatch(Guid commandId, Guid id, Guid version, DateOnly date,
        string? freightProvider = null, CancellationToken ct = default) =>
        Mutate(commandId, id, version, "Dispatch", new { date, freightProvider }, async (s, _, shipment) =>
        {
            if (shipment.Status != OutboundStatus.Ready) throw new InvalidOperationException("Mark the shipment ready before dispatch.");
            var warehouse = await s.Warehouses.Warehouses.FromSqlInterpolated(
                $"SELECT * FROM warehouse.warehouses WHERE id={shipment.WarehouseId} FOR SHARE").SingleAsync(ct);
            if (warehouse.RequirePicking && !shipment.PickingRequired || warehouse.RequirePacking && !shipment.PackingRequired)
                throw new InvalidOperationException("Warehouse policy changed. Cancel and recreate work using the required controls.");
            var grants = await s.Warehouses.OutstandingAllocations().Where(g => g.WorkId == id).ToListAsync(ct);
            var selected = grants.GroupBy(g => (g.OrderLineId, g.BinId)).Select(g => new ShippingSelection(g.Key.OrderLineId, g.Key.BinId, g.Sum(a => a.Outstanding))).ToArray();
            foreach (var group in shipment.Lines.GroupBy(l => l.OrderLineId))
                if (selected.Where(l => l.OrderLineId == group.Key).Sum(l => l.Quantity) != group.Sum(l => l.Executable(shipment.PickingRequired)))
                    throw new InvalidOperationException("Work reservations do not match the confirmed shipment quantities.");
            await sales.ShipInTransaction(s, commandId, shipment.OrderId, date, selected, false, ct, freightProvider, id);
            shipment.Dispatch(commandId);
        }, ct);

    public Task<WarehouseExecutionDetail> Inspect(Guid id, CancellationToken ct = default) => Run(async (s, db) =>
    {
        var shipment = await Load(db, id, ct);
        await AuthorizeShipment(shipment, "ReadWarehouseWork", ct);
        var grants = await s.Warehouses.OutstandingAllocations().Where(g => g.WorkId == id).OrderBy(g => g.Id).ToListAsync(ct);
        foreach (var grant in grants)
        { await Require("ReadAllocation", grant.Id, ct); await Require("ReadStock", grant.ItemId, ct); await Require("ReadStock", grant.BinId, ct); }
        var ticket = await Ticket(db, id, ct);
        var confirmations = ticket is null ? [] : await db.PickConfirmations.Where(c => c.TicketId == ticket.Id).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToListAsync(ct);
        return new WarehouseExecutionDetail(shipment, ticket, grants, confirmations);
    }, ct);

    public Task<OutboundShipment> Get(Guid id, CancellationToken ct = default) => Run(async (s, db) =>
    {
        var shipment = await Load(db, id, ct);
        await AuthorizeShipment(shipment, "ReadWarehouseWork", ct);
        return shipment;
    }, ct);

    public Task<IReadOnlyList<OutboundQueueItem>> OutboundQueue(Guid warehouseId, int limit = 100, CancellationToken ct = default) =>
        Run<IReadOnlyList<OutboundQueueItem>>(async (_, db) =>
        {
            if (limit is < 1 or > 500) throw new ArgumentException("Limit must be 1–500.");
            await Require("ReadWarehouseWork", warehouseId, ct);
            var rows = await db.Shipments.AsNoTracking().Where(s => s.WarehouseId == warehouseId
                && s.Status != OutboundStatus.Dispatched && s.Status != OutboundStatus.Cancelled)
                .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).Take(limit)
                .Select(s => new OutboundQueueItem(s.Id, s.Number, s.OrderId, s.Status, s.Version)).ToListAsync(ct);
            foreach (var row in rows) { await Require("ReadWarehouseWork", row.Id, ct); await Require("ReadWarehouseWork", row.OrderId, ct); }
            return rows;
        }, ct);

    public Task<IReadOnlyList<WarehouseWorkItem>> WorkQueue(Guid warehouseId, string? worker = null, int limit = 100, CancellationToken ct = default) =>
        Run<IReadOnlyList<WarehouseWorkItem>>(async (_, db) =>
        {
            if (limit is < 1 or > 500) throw new ArgumentException("Limit must be 1–500.");
            await Require("ReadWarehouseWork", warehouseId, ct);
            var query = from ticket in db.PickTickets.AsNoTracking()
                        join shipment in db.Shipments on ticket.ShipmentId equals shipment.Id
                        where shipment.WarehouseId == warehouseId && (ticket.Status == PickWorkStatus.Released || ticket.Status == PickWorkStatus.InProgress)
                            && (worker == null || ticket.AssignedTo == worker)
                        orderby ticket.CreatedAt, ticket.Id
                        select new WarehouseWorkItem(ticket.Id, shipment.Id, shipment.OrderId, warehouseId, ticket.AssignedTo, ticket.Status, shipment.Version);
            var work = await query.Take(limit).ToListAsync(ct);
            foreach (var row in work)
            { await Require("ReadWarehouseWork", row.ShipmentId, ct); await Require("ReadWarehouseWork", row.OrderId, ct); }
            return work;
        }, ct);

    public Task<WarehouseFacility> SetPolicy(Guid commandId, Guid warehouseId, Guid expectedVersion,
        bool requirePicking, bool requirePacking, CancellationToken ct = default) => Run(async (s, db) =>
    {
        await Require("MaintainWarehouseExecutionPolicy", warehouseId, ct);
        await Fence(s, commandId, ct);
        var warehouse = await s.Warehouses.Warehouses.FromSqlInterpolated(
            $"SELECT * FROM warehouse.warehouses WHERE id={warehouseId} FOR UPDATE").SingleAsync(ct);
        var request = JsonSerializer.Serialize(new { expectedVersion, requirePicking, requirePacking });
        if (await Replay(db, commandId, warehouseId, "SetPolicy", request, ct)) return warehouse;
        if (warehouse.Version != expectedVersion) throw new DbUpdateConcurrencyException("Warehouse policy changed. Refresh before saving.");
        warehouse.SetExecutionPolicy(requirePicking, requirePacking);
        await s.Warehouses.SaveChangesAsync(ct);
        db.Add(new WarehouseCommand(commandId, warehouseId, "SetPolicy", request, Actor(), JsonSerializer.Serialize(new { warehouse.RequirePicking, warehouse.RequirePacking, warehouse.Version })));
        await db.SaveChangesAsync(ct);
        return warehouse;
    }, ct);

    private Task<OutboundShipment> Mutate(Guid commandId, Guid id, Guid version, string operation, object values,
        Func<AccountingSession, WarehouseManagementDbContext, OutboundShipment, Task> action, CancellationToken ct)
    {
        var request = JsonSerializer.Serialize(new { version, Values = values });
        return Run(async (s, db) =>
        {
            await Require(operation + "WarehouseWork", id, ct);
            await Fence(s, commandId, ct);
            var orderId = await db.Shipments.Where(w => w.Id == id).Select(w => w.OrderId).SingleAsync(ct);
            await LockOrder(s, orderId, ct);
            var shipment = await db.Shipments.FromSqlInterpolated($"SELECT * FROM wms.outbound_shipments WHERE id={id} FOR UPDATE")
                .Include(w => w.Lines).Include(w => w.Cartons).ThenInclude(c => c.Contents).AsSplitQuery().SingleAsync(ct);
            await AuthorizeShipment(shipment, operation + "WarehouseWork", ct);
            if (await Replay(db, commandId, id, operation, request, ct)) return shipment;
            if (shipment.Version != version) throw new DbUpdateConcurrencyException("Warehouse work changed. Refresh before confirming.");
            await action(s, db, shipment);
            shipment.Version = Guid.NewGuid();
            await Record(s, db, commandId, shipment, operation, request, ct);
            return shipment;
        }, ct);
    }

    private async Task AuthorizeShipment(OutboundShipment shipment, string operation, CancellationToken ct)
    {
        await Require(operation, shipment.Id, ct); await Require(operation, shipment.OrderId, ct);
        await Require(operation, shipment.WarehouseId, ct);
        if (shipment.StagingBinId is { } staging) await Require(operation, staging, ct);
        foreach (var line in shipment.Lines)
        { await Require(operation, line.OrderLineId, ct); await Require(operation, line.ItemId, ct); await Require(operation, line.SourceBinId, ct); }
    }

    private async Task ReturnReservation(AccountingSession s, Guid commandId, AllocationGrant grant, decimal quantity, string reason, CancellationToken ct)
    {
        await Require("ReleaseAllocation", grant.Id, ct);
        var remaining = await s.Warehouses.OutstandingAllocations().Where(g => g.Id == grant.Id).Select(g => g.Outstanding).SingleOrDefaultAsync(ct);
        if (remaining < quantity) throw new InvalidOperationException("Reservation no longer covers this quantity.");
        s.Warehouses.Add(new AllocationEvent(commandId, grant.Id, AllocationEventKind.Released, quantity, JsonSerializer.Serialize(new { reason, grant.WorkId })));
        s.Warehouses.Add(new AllocationGrant(Guid.NewGuid(), commandId, grant.OrderId, grant.OrderLineId,
            grant.ItemId, grant.WarehouseId, grant.BinId, quantity, JsonSerializer.Serialize(new { reason, grant.WorkId })));
        await s.Warehouses.SaveAllocations(ct);
    }

    private async Task Record(AccountingSession s, WarehouseManagementDbContext db, Guid commandId, OutboundShipment shipment,
        string operation, string request, CancellationToken ct)
    {
        if (!await s.Warehouses.AllocationCommands.AnyAsync(c => c.Id == commandId, ct)
            && (await s.Warehouses.AllocationGrants.AnyAsync(g => g.CommandId == commandId, ct)
                || await s.Warehouses.AllocationEvents.AnyAsync(e => e.CommandId == commandId, ct)))
        {
            s.Warehouses.Add(new AllocationCommand(commandId, shipment.OrderId, operation, request, Actor(),
                ExecutionGraph.Evaluate(_ => true), JsonSerializer.Serialize(new { WorkId = shipment.Id })));
            await s.Warehouses.SaveAllocations(ct);
        }
        await db.SaveChangesAsync(ct);
        db.Add(new WarehouseCommand(commandId, shipment.Id, operation, request, Actor(), JsonSerializer.Serialize(shipment)));
        await db.SaveChangesAsync(ct);
    }

    private async Task<bool> Replay(WarehouseManagementDbContext db, Guid commandId, Guid resourceId, string operation, string request, CancellationToken ct)
    {
        var previous = await db.Commands.SingleOrDefaultAsync(c => c.Id == commandId, ct);
        if (previous is null) return false;
        if (previous.ResourceId != resourceId || previous.Operation != operation || previous.Request != request || previous.Actor != Actor())
            throw new InvalidOperationException("Command UUID belongs to a different request or actor.");
        return true;
    }
    private static Task<OutboundShipment> Load(WarehouseManagementDbContext db, Guid id, CancellationToken ct) =>
        db.Shipments.Include(s => s.Lines).Include(s => s.Cartons).ThenInclude(c => c.Contents).AsSplitQuery().SingleAsync(s => s.Id == id, ct);
    private static Task<PickTicket?> Ticket(WarehouseManagementDbContext db, Guid id, CancellationToken ct) => db.PickTickets.SingleOrDefaultAsync(t => t.ShipmentId == id, ct);
    private static Task<SalesOrder> LockOrder(AccountingSession s, Guid id, CancellationToken ct) =>
        s.Sales.SalesOrders.FromSqlInterpolated($"SELECT * FROM sales.sales_orders WHERE id={id} FOR UPDATE").SingleAsync(ct);
    private static Task Fence(AccountingSession s, Guid commandId, CancellationToken ct)
    {
        if (commandId == Guid.Empty) throw new ArgumentException("A stable command UUID is required.");
        return s.Stock.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({commandId.ToString()}, 0))", ct);
    }
    private async Task Require(string operation, Guid resource, CancellationToken ct)
    { if (!await authorizer.IsAllowed(operation, resource, ct)) throw new UnauthorizedAccessException("Warehouse operation denied."); }
    private string Actor() => !string.IsNullOrWhiteSpace(actor.ActorId) && actor.ActorId.Length <= 200 ? actor.ActorId : throw new InvalidOperationException("A valid warehouse actor is required.");
    private static decimal Canonical(decimal quantity) => decimal.Parse(quantity.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
    private static string Reason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return reason.Trim().Length <= 500 ? reason.Trim() : throw new ArgumentException("Reason must be at most 500 characters.");
    }
    private async Task<T> Run<T>(Func<AccountingSession, WarehouseManagementDbContext, Task<T>> action, CancellationToken ct)
    {
        _ = Actor();
        for (var attempt = 0; ; attempt++)
        {
            var audit = new AuditingSaveChangesInterceptor(time, actor);
            await using var session = await AccountingSession.Open(source, audit, ct, shipping: true);
            await using var db = new WarehouseManagementDbContext(new DbContextOptionsBuilder<WarehouseManagementDbContext>()
                .UseNpgsql(session.Stock.Database.GetDbConnection(), pg => pg.UseParadeDb()).AddInterceptors(audit).Options) { Posting = true };
            await db.Database.UseTransactionAsync(session.Stock.Database.CurrentTransaction!.GetDbTransaction(), ct);
            try { var result = await action(session, db); await session.Commit(ct); return result; }
            catch (Exception e) when (attempt < 3 && Retryable(e)) { }
        }
    }
    private static bool Retryable(Exception e)
    {
        for (Exception? cause = e; cause is not null; cause = cause.InnerException)
            if (cause is PostgresException { SqlState: "40001" or "40P01" }) return true;
        return false;
    }
}
