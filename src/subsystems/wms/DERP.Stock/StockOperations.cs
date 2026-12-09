using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Events;
using Microsoft.EntityFrameworkCore.Storage;
using DERP.Data;
using DERP.Inventory;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Stock;

public sealed class StockBlockedException(DecisionEvaluation evaluation) : InvalidOperationException("Stock posting blocked.")
{
    public DecisionEvaluation Evaluation { get; } = evaluation;
}

public sealed record StockPreview(DecisionEvaluation Evaluation, DateTimeOffset EvaluatedAt,
    Guid? ItemVersion, decimal SourceOnHand, decimal DestinationOnHand);

/// <summary>Quantity-only posting boundary. Hosts must supply resource-aware authorization.</summary>
public sealed partial class StockOperations(NpgsqlDataSource dataSource, ICurrentActor currentActor,
    TimeProvider timeProvider, IOperationAuthorizer authorizer, IEventPublisherFactory? eventPublishers = null)
{
    public static DecisionGraph PostingGraph { get; } = Graph(2);
    public static DecisionGraph Graph(int version)
    {
        if (version is not (1 or 2)) throw new ArgumentException("Unknown stock graph version.");
        return new("StockPosting", version, "item", Array.AsReadOnly(new[]
        {
            new DecisionNode("item", "Does the item exist?", "warehouses", "blocked"),
            new DecisionNode("warehouses", version == 1 ? "Do the required warehouses exist?" : "Do the required bins and warehouses exist?", "destination", "blocked"),
            new DecisionNode("destination", version == 1 ? "Is an incoming warehouse active?" : "Are the receiving bin and warehouse active?", "availability", "blocked"),
            new DecisionNode("availability", version == 1 ? "Is there enough stock for any reduction?" : "Does unallocated bin stock cover this withdrawal?", "posted", "blocked")
        }), Array.AsReadOnly(new[] { new DecisionOutcome("posted", "Post movement"), new DecisionOutcome("blocked", "Posting blocked") }));
    }

    public Task<StockMovement> Receive(Guid commandId, Guid itemId, Guid binId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Receipt, itemId, null, binId, quantity, date, reason), ct);

    public Task<StockMovement> Issue(Guid commandId, Guid itemId, Guid binId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Issue, itemId, binId, null, quantity, date, reason), ct);

    /// <summary>Signed delta, not a replacement count.</summary>
    public Task<StockMovement> Adjust(Guid commandId, Guid itemId, Guid binId, decimal delta,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Adjustment, itemId, null, binId, delta, date, reason), ct);

    public Task<StockMovement> Transfer(Guid commandId, Guid itemId, Guid sourceId, Guid destinationId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Transfer, itemId, sourceId, destinationId, quantity, date, reason), ct);

    public async Task<StockMovement> Post(StockRequest request, CancellationToken ct = default)
    {
        request = request.Canonical();
        await Authorize(request, ct);
        return await Run(session => PostInTransaction(request, session.Inventory, session.Warehouses, session.Stock, ct), ct);
    }

    // Trusted integration enlists the same posting rules in its existing transaction.
    // Caller owns whole-transaction commit/retry; authorization and locks remain here.
    internal async Task<StockMovement> PostInTransaction(StockRequest request, InventoryDbContext inventory,
        WarehouseDbContext warehouses, StockDbContext stock, CancellationToken ct, StockEventProvenance? provenance = null)
    {
        request = request.Canonical();
        await Authorize(request, ct);
        var actor = Actor();
        // Serializes identical command IDs even when they target different items.
        await stock.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({request.CommandId.ToString()}, 0))", ct);
        var existing = await stock.Movements.SingleOrDefaultAsync(m => m.Id == request.CommandId, ct);
        if (existing is not null)
        {
            if (!existing.Matches(request, actor))
                throw new InvalidOperationException("Command ID already belongs to another request or actor.");
            return existing;
        }

        var facts = await LoadFacts(inventory, warehouses, stock, request, ct);
        var evaluation = Evaluate(request, facts);
        if (evaluation.Outcome != "posted") throw new StockBlockedException(evaluation);
        var evidence = JsonSerializer.Serialize(new
        {
            GraphId = PostingGraph.Id, PostingGraph.Version, Evaluation = evaluation,
            ItemNumber = facts.Item!.Number, ItemName = facts.Item.Name, ItemVersion = facts.Item.Version,
            StockingUnit = facts.Item.StockingUnit,
            SourceCode = facts.Source?.Code, SourceName = facts.Source?.Name,
            SourceWarehouseCode = facts.SourceWarehouse?.Code, SourceWarehouseName = facts.SourceWarehouse?.Name,
            DestinationCode = facts.Destination?.Code, DestinationName = facts.Destination?.Name,
            DestinationWarehouseCode = facts.DestinationWarehouse?.Code, DestinationWarehouseName = facts.DestinationWarehouse?.Name,
            facts.SourceOnHand, facts.DestinationOnHand, facts.SourceAllocated, facts.DestinationAllocated
        });
        var publisher = eventPublishers?.ForModule<DERP.ModuleDeclarations.StockModule>()
            ?? throw new InvalidOperationException("Configure the shared transactional event publisher before posting Stock facts.");
        var movement = new StockMovement(request, facts.Item.StockingUnit, evidence) { CreatedBy = actor };
        stock.Posting = true;
        stock.Add(movement);
        await stock.SaveChangesAsync(ct);
        var entities = new List<EventEntityReference> { new("wms.stock.movement", movement.Id), new("ims.inventory.item", movement.ItemId) };
        foreach (var warehouse in new[] { facts.SourceWarehouse?.Id, facts.DestinationWarehouse?.Id }.OfType<Guid>().Distinct()) entities.Add(new("wms.warehouse", warehouse));
        foreach (var bin in new[] { movement.SourceBinId, movement.DestinationBinId }.OfType<Guid>().Distinct()) entities.Add(new("wms.bin", bin));
        if (provenance is not null) entities.AddRange(provenance.Entities);
        var fact = new StockMovementFact(movement.Id, movement.ItemId, facts.SourceWarehouse?.Id, facts.DestinationWarehouse?.Id,
            movement.SourceBinId, movement.DestinationBinId, movement.Quantity, movement.StockingUnit, movement.MovementDate);
        var transaction = stock.Database.CurrentTransaction?.GetDbTransaction() ?? throw new InvalidOperationException("Stock publication requires the shared transaction.");
        await publisher.Publish(transaction, StockEvents.Type(movement.Kind), new EventPublication<StockMovementFact>(movement.Id, fact, movement.CreatedAt,
            CorrelationId: provenance?.CorrelationId, Entities: entities), ct);
        return movement;
    }

    /// <summary>Advisory current facts; does not reserve stock or replay a previous command.</summary>
    public async Task<StockPreview> Explain(StockRequest request, CancellationToken ct = default)
    {
        request = request.Canonical();
        await Authorize(request, ct);
        return await Run(async session =>
        {
            // Same locks as posting keep the availability preview coherent, but write nothing.
            var facts = await LoadFacts(session.Inventory, session.Warehouses, session.Stock, request, ct);
            return new StockPreview(Evaluate(request, facts), timeProvider.GetUtcNow(),
                facts.Item?.Version, facts.SourceOnHand, facts.DestinationOnHand);
        }, ct);
    }

    /// <summary>Current posted on-hand, including all business dates. Inactive warehouses remain readable.</summary>
    public async Task<decimal> OnHand(Guid itemId, Guid binId, CancellationToken ct = default)
    {
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", binId, ct);
        return await Run(session => Balance(session.Stock, itemId, binId, ct), ct);
    }

    public async Task<BinStockPosition> Availability(Guid itemId, Guid binId, CancellationToken ct = default)
    {
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", binId, ct);
        return await Run(async session =>
        {
            await StockAvailability.LockItems(session.Inventory, [itemId], ct);
            return await StockAvailability.Read(session.Stock, session.Warehouses, itemId, binId, ct);
        }, ct);
    }

    public async Task<StockMovement?> History(Guid commandId, CancellationToken ct = default)
    {
        await Require("ReadStockHistory", commandId, ct);
        return await Run(async session =>
        {
            var movement = await session.Stock.Movements.AsNoTracking().SingleOrDefaultAsync(m => m.Id == commandId, ct);
            if (movement is not null)
            {
                await Require("ReadStock", movement.ItemId, ct);
                if (movement.SourceBinId is { } source) await Require("ReadStock", source, ct);
                if (movement.DestinationBinId is { } destination) await Require("ReadStock", destination, ct);
            }
            return movement;
        }, ct);
    }

    private sealed record Facts(Item? Item, Bin? Source, Bin? Destination,
        WarehouseFacility? SourceWarehouse, WarehouseFacility? DestinationWarehouse,
        decimal SourceOnHand, decimal DestinationOnHand, decimal SourceAllocated, decimal DestinationAllocated);

    private static async Task<Facts> LoadFacts(InventoryDbContext inventory, WarehouseDbContext locationContext, StockDbContext stock, StockRequest request, CancellationToken ct)
    {
        var items = await inventory.Items.FromSqlInterpolated(
            $"SELECT * FROM inventory.items WHERE id = {request.ItemId} FOR UPDATE").ToListAsync(ct);
        var warehouseIds = await locationContext.Bins
            .Where(b => b.Id == request.SourceBinId || b.Id == request.DestinationBinId)
            .Select(b => b.WarehouseId).Distinct().ToArrayAsync(ct);
        var warehouses = await locationContext.Warehouses.FromSqlInterpolated($"""
            SELECT * FROM warehouse.warehouses WHERE id = ANY({warehouseIds}) ORDER BY id FOR SHARE
            """).ToListAsync(ct);
        var bins = await locationContext.Bins.FromSqlInterpolated($"""
            SELECT * FROM warehouse.bins WHERE id = {request.SourceBinId} OR id = {request.DestinationBinId}
            ORDER BY id FOR SHARE
            """).ToListAsync(ct);
        var from = request.SourceBinId is { } source
            ? await StockAvailability.Read(stock, locationContext, request.ItemId, source, ct) : new BinStockPosition(0, 0);
        var to = request.DestinationBinId is { } destination
            ? await StockAvailability.Read(stock, locationContext, request.ItemId, destination, ct) : new BinStockPosition(0, 0);
        var sourceBin = bins.SingleOrDefault(b => b.Id == request.SourceBinId);
        var destinationBin = bins.SingleOrDefault(b => b.Id == request.DestinationBinId);
        return new(items.SingleOrDefault(), sourceBin, destinationBin,
            warehouses.SingleOrDefault(w => w.Id == sourceBin?.WarehouseId),
            warehouses.SingleOrDefault(w => w.Id == destinationBin?.WarehouseId), from.OnHand, to.OnHand, from.Allocated, to.Allocated);
    }

    private static DecisionEvaluation Evaluate(StockRequest request, Facts facts) => PostingGraph.Evaluate(id => id switch
    {
        "item" => facts.Item is not null,
        "warehouses" => (request.SourceBinId is null || facts.Source is not null)
            && (request.DestinationBinId is null || facts.Destination is not null),
        // Permit draining inactive warehouses; never add stock to them.
        "destination" => request.DestinationBinId is null || request.Quantity < 0
            || (facts.Destination!.IsActive && facts.DestinationWarehouse!.IsActive),
        "availability" => request.Kind switch
        {
            StockMovementKind.Issue or StockMovementKind.Transfer => facts.SourceOnHand - facts.SourceAllocated >= request.Quantity,
            StockMovementKind.Adjustment when request.Quantity < 0 => facts.DestinationOnHand - facts.DestinationAllocated >= -request.Quantity,
            _ => true
        },
        _ => throw new InvalidOperationException("Unknown stock decision.")
    });

    private static Task<decimal> Balance(StockDbContext db, Guid item, Guid warehouse, CancellationToken ct) =>
        db.Movements.Where(m => m.ItemId == item && (m.SourceBinId == warehouse || m.DestinationBinId == warehouse))
            .SumAsync(m => (m.DestinationBinId == warehouse ? m.Quantity : 0m)
                - (m.SourceBinId == warehouse ? m.Quantity : 0m), ct);

    private async Task Authorize(StockRequest request, CancellationToken ct)
    {
        var operation = request.Kind.ToString();
        await Require(operation, request.ItemId, ct);
        if (request.SourceBinId is { } source) await Require(operation, source, ct);
        if (request.DestinationBinId is { } destination) await Require(operation, destination, ct);
    }

    private async Task Require(string operation, Guid resource, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, resource, ct)) throw new UnauthorizedAccessException("Stock operation denied.");
    }

    private string Actor() => !string.IsNullOrWhiteSpace(currentActor.ActorId) && currentActor.ActorId.Length <= DerpDataDefaults.AuditActorMaxLength
        ? currentActor.ActorId : throw new InvalidOperationException("A valid posting actor is required.");

    private async Task<T> Run<T>(Func<StockSession, Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var session = await StockSession.Open(dataSource, new AuditingSaveChangesInterceptor(timeProvider, currentActor), ct);
            try
            {
                var result = await action(session);
                await session.Commit(ct);
                return result;
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { /* rollback/dispose; retry with fresh state */ }
        }
    }

    private static bool Retryable(Exception ex)
    {
        for (Exception? cause = ex; cause is not null; cause = cause.InnerException)
            if (cause is PostgresException { SqlState: "40001" or "40P01" }) return true;
        return false;
    }
}
