using System.Text.Json;
using DERP.Abstractions;
using DERP.Data;
using DERP.Inventory;
using DERP.Locations;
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
public sealed class StockOperations(NpgsqlDataSource dataSource, ICurrentActor currentActor,
    TimeProvider timeProvider, IOperationAuthorizer authorizer)
{
    public static DecisionGraph PostingGraph { get; } = new("StockPosting", 1, "item",
        Array.AsReadOnly(new[]
        {
            new DecisionNode("item", "Does the item exist?", "locations", "blocked"),
            new DecisionNode("locations", "Do the required locations exist?", "destination", "blocked"),
            new DecisionNode("destination", "Is an incoming location active?", "availability", "blocked"),
            new DecisionNode("availability", "Is there enough stock for any reduction?", "posted", "blocked")
        }),
        Array.AsReadOnly(new[] { new DecisionOutcome("posted", "Post movement"), new DecisionOutcome("blocked", "Posting blocked") }));

    public Task<StockMovement> Receive(Guid commandId, Guid itemId, Guid locationId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Receipt, itemId, null, locationId, quantity, date, reason), ct);

    public Task<StockMovement> Issue(Guid commandId, Guid itemId, Guid locationId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Issue, itemId, locationId, null, quantity, date, reason), ct);

    /// <summary>Signed delta, not a replacement count.</summary>
    public Task<StockMovement> Adjust(Guid commandId, Guid itemId, Guid locationId, decimal delta,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Adjustment, itemId, null, locationId, delta, date, reason), ct);

    public Task<StockMovement> Transfer(Guid commandId, Guid itemId, Guid sourceId, Guid destinationId, decimal quantity,
        DateOnly date, string reason, CancellationToken ct = default) =>
        Post(new(commandId, StockMovementKind.Transfer, itemId, sourceId, destinationId, quantity, date, reason), ct);

    public async Task<StockMovement> Post(StockRequest request, CancellationToken ct = default)
    {
        request = request.Canonical();
        await Authorize(request, ct);
        return await Run(session => PostInTransaction(request, session.Inventory, session.Locations, session.Stock, ct), ct);
    }

    // Trusted integration enlists the same posting rules in its existing transaction.
    // Caller owns whole-transaction commit/retry; authorization and locks remain here.
    internal async Task<StockMovement> PostInTransaction(StockRequest request, InventoryDbContext inventory,
        LocationsDbContext locations, StockDbContext stock, CancellationToken ct)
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

        var facts = await LoadFacts(inventory, locations, stock, request, ct);
        var evaluation = Evaluate(request, facts);
        if (evaluation.Outcome != "posted") throw new StockBlockedException(evaluation);
        var evidence = JsonSerializer.Serialize(new
        {
            GraphId = PostingGraph.Id, PostingGraph.Version, Evaluation = evaluation,
            ItemNumber = facts.Item!.Number, ItemName = facts.Item.Name, ItemVersion = facts.Item.Version,
            StockingUnit = facts.Item.StockingUnit,
            SourceCode = facts.Source?.Code, SourceName = facts.Source?.Name,
            DestinationCode = facts.Destination?.Code, DestinationName = facts.Destination?.Name,
            facts.SourceOnHand, facts.DestinationOnHand
        });
        var movement = new StockMovement(request, facts.Item.StockingUnit, evidence) { CreatedBy = actor };
        stock.Posting = true;
        stock.Add(movement);
        await stock.SaveChangesAsync(ct);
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
            var facts = await LoadFacts(session.Inventory, session.Locations, session.Stock, request, ct);
            return new StockPreview(Evaluate(request, facts), timeProvider.GetUtcNow(),
                facts.Item?.Version, facts.SourceOnHand, facts.DestinationOnHand);
        }, ct);
    }

    /// <summary>Current posted on-hand, including all business dates. Inactive locations remain readable.</summary>
    public async Task<decimal> OnHand(Guid itemId, Guid locationId, CancellationToken ct = default)
    {
        await Require("ReadStock", itemId, ct);
        await Require("ReadStock", locationId, ct);
        return await Run(session => Balance(session.Stock, itemId, locationId, ct), ct);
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
                if (movement.SourceLocationId is { } source) await Require("ReadStock", source, ct);
                if (movement.DestinationLocationId is { } destination) await Require("ReadStock", destination, ct);
            }
            return movement;
        }, ct);
    }

    private sealed record Facts(Item? Item, Location? Source, Location? Destination, decimal SourceOnHand, decimal DestinationOnHand);

    private static async Task<Facts> LoadFacts(InventoryDbContext inventory, LocationsDbContext locationContext, StockDbContext stock, StockRequest request, CancellationToken ct)
    {
        var items = await inventory.Items.FromSqlInterpolated(
            $"SELECT * FROM inventory.items WHERE id = {request.ItemId} FOR UPDATE").ToListAsync(ct);
        var locations = await locationContext.Locations.FromSqlInterpolated($"""
            SELECT * FROM locations.locations
            WHERE id = {request.SourceLocationId} OR id = {request.DestinationLocationId}
            ORDER BY id FOR SHARE
            """).ToListAsync(ct);
        var from = request.SourceLocationId is { } source ? await Balance(stock, request.ItemId, source, ct) : 0;
        var to = request.DestinationLocationId is { } destination ? await Balance(stock, request.ItemId, destination, ct) : 0;
        return new(items.SingleOrDefault(), locations.SingleOrDefault(l => l.Id == request.SourceLocationId),
            locations.SingleOrDefault(l => l.Id == request.DestinationLocationId), from, to);
    }

    private static DecisionEvaluation Evaluate(StockRequest request, Facts facts) => PostingGraph.Evaluate(id => id switch
    {
        "item" => facts.Item is not null,
        "locations" => (request.SourceLocationId is null || facts.Source is not null)
            && (request.DestinationLocationId is null || facts.Destination is not null),
        // Permit draining inactive locations; never add stock to them.
        "destination" => request.DestinationLocationId is null || request.Quantity < 0 || facts.Destination!.IsActive,
        "availability" => request.Kind switch
        {
            StockMovementKind.Issue or StockMovementKind.Transfer => facts.SourceOnHand >= request.Quantity,
            StockMovementKind.Adjustment when request.Quantity < 0 => facts.DestinationOnHand >= -request.Quantity,
            _ => true
        },
        _ => throw new InvalidOperationException("Unknown stock decision.")
    });

    private static Task<decimal> Balance(StockDbContext db, Guid item, Guid location, CancellationToken ct) =>
        db.Movements.Where(m => m.ItemId == item && (m.SourceLocationId == location || m.DestinationLocationId == location))
            .SumAsync(m => (m.DestinationLocationId == location ? m.Quantity : 0m)
                - (m.SourceLocationId == location ? m.Quantity : 0m), ct);

    private async Task Authorize(StockRequest request, CancellationToken ct)
    {
        var operation = request.Kind.ToString();
        await Require(operation, request.ItemId, ct);
        if (request.SourceLocationId is { } source) await Require(operation, source, ct);
        if (request.DestinationLocationId is { } destination) await Require(operation, destination, ct);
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
