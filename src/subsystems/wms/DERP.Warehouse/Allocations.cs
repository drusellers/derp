using DERP.Abstractions;
using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse;

public enum AllocationEventKind { Released, Consumed }

/// <summary>A retained grant of physical bin stock to one accepted sales line. It does not move stock.</summary>
public sealed class AllocationGrant : Entity<Guid>
{
    private AllocationGrant() { }
    internal AllocationGrant(Guid id, Guid commandId, Guid orderId, Guid lineId, Guid itemId,
        Guid warehouseId, Guid binId, decimal quantity, string evidence, Guid? workId = null)
    {
        AllocationPolicy.RequireQuantity(quantity);
        if (new[] { id, commandId, orderId, lineId, itemId, warehouseId, binId }.Contains(Guid.Empty))
            throw new ArgumentException("Allocation identities are required.");
        Id = id; CommandId = commandId; OrderId = orderId; OrderLineId = lineId; ItemId = itemId;
        WarehouseId = warehouseId; BinId = binId; Quantity = quantity; EvidenceJson = evidence; WorkId = workId;
    }
    public Guid CommandId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid OrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid BinId { get; private set; }
    public decimal Quantity { get; private set; }
    public string EvidenceJson { get; private set; } = "";
    public Guid? WorkId { get; private set; }
}

/// <summary>Partial release or consumption of a grant, never a mutable allocation balance.</summary>
public sealed class AllocationEvent : Entity<Guid>
{
    private AllocationEvent() { }
    internal AllocationEvent(Guid commandId, Guid grantId, AllocationEventKind kind, decimal quantity,
        string evidence, Guid? shipmentId = null, Guid? movementId = null)
    {
        AllocationPolicy.RequireQuantity(quantity);
        if (commandId == Guid.Empty || grantId == Guid.Empty || !Enum.IsDefined(kind)
            || (kind == AllocationEventKind.Consumed ? shipmentId is null || movementId is null
                || shipmentId == Guid.Empty || movementId == Guid.Empty : shipmentId is not null || movementId is not null))
            throw new ArgumentException("Invalid allocation event links.");
        Id = Guid.NewGuid(); CommandId = commandId; GrantId = grantId; Kind = kind; Quantity = quantity;
        EvidenceJson = evidence; ShipmentId = shipmentId; StockMovementId = movementId;
    }
    public Guid CommandId { get; private set; }
    public Guid GrantId { get; private set; }
    public AllocationEventKind Kind { get; private set; }
    public decimal Quantity { get; private set; }
    public Guid? ShipmentId { get; private set; }
    public Guid? StockMovementId { get; private set; }
    public string EvidenceJson { get; private set; } = "";
}

public sealed class AllocationCommand : Entity<Guid>
{
    private AllocationCommand() { }
    internal AllocationCommand(Guid id, Guid orderId, string operation, string request, string actor,
        DecisionEvaluation evaluation, string evidence)
    {
        if (id == Guid.Empty || orderId == Guid.Empty) throw new ArgumentException("Command and order are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        Id = id; OrderId = orderId; Operation = operation; Request = request; Actor = actor;
        GraphId = evaluation.GraphId ?? throw new ArgumentException("Graph identity is required.");
        GraphVersion = evaluation.DefinitionVersion ?? throw new ArgumentException("Graph version is required.");
        EvaluationJson = System.Text.Json.JsonSerializer.Serialize(evaluation); EvidenceJson = evidence;
    }
    public Guid OrderId { get; private set; }
    public string Operation { get; private set; } = "";
    public string Request { get; private set; } = "";
    public string Actor { get; private set; } = "";
    public string GraphId { get; private set; } = "";
    public int GraphVersion { get; private set; }
    public string EvaluationJson { get; private set; } = "";
    public string EvidenceJson { get; private set; } = "";
}

public static class AllocationPolicy
{
    public static void RequireQuantity(decimal quantity)
    {
        if (quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Use a positive quantity with at most four decimals.");
    }
    public static bool CanGrant(decimal quantity, decimal unshipped, decimal lineAllocated, decimal onHand, decimal binAllocated)
        => quantity > 0 && quantity <= 999999999999999.9999m && decimal.Round(quantity, 4) == quantity
            && unshipped >= 0 && lineAllocated >= 0 && onHand >= 0 && binAllocated >= 0
            && quantity <= unshipped - lineAllocated && quantity <= onHand - binAllocated;
}

public sealed class OutstandingAllocation
{
    public Guid Id { get; init; }
    public Guid CommandId { get; init; }
    public Guid OrderId { get; init; }
    public Guid OrderLineId { get; init; }
    public Guid ItemId { get; init; }
    public Guid WarehouseId { get; init; }
    public Guid BinId { get; init; }
    public Guid? WorkId { get; init; }
    public decimal Granted { get; init; }
    public decimal Outstanding { get; init; }
}

public static class AllocationQueries
{
    /// <summary>Physical reservations only. Do not subtract these again while netting the same sales demand.</summary>
    public static IQueryable<OutstandingAllocation> OutstandingAllocations(this WarehouseDbContext db) =>
        db.AllocationGrants.AsNoTracking().Select(g => new OutstandingAllocation
        {
            Id = g.Id, CommandId = g.CommandId, OrderId = g.OrderId, OrderLineId = g.OrderLineId, ItemId = g.ItemId,
            WarehouseId = g.WarehouseId, BinId = g.BinId, WorkId = g.WorkId, Granted = g.Quantity,
            Outstanding = g.Quantity - (db.AllocationEvents.Where(e => e.GrantId == g.Id).Sum(e => (decimal?)e.Quantity) ?? 0)
        }).Where(g => g.Outstanding > 0);
}
