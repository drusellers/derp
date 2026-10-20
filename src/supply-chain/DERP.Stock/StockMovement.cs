using DERP.Data;

namespace DERP.Stock;

public enum StockMovementKind { Receipt, Issue, Adjustment, Transfer }

/// <summary>Quantity is signed only for adjustments. A transfer is one indivisible, balanced record.</summary>
public sealed record StockRequest(Guid CommandId, StockMovementKind Kind, Guid ItemId,
    Guid? SourceLocationId, Guid? DestinationLocationId, decimal Quantity, DateOnly MovementDate, string Reason)
{
    public StockRequest Canonical()
    {
        if (CommandId == Guid.Empty || ItemId == Guid.Empty || MovementDate == default)
            throw new ArgumentException("Command, item and movement date are required.");
        if (!Enum.IsDefined(Kind) || Quantity == 0 || Quantity < -999999999999999.9999m
            || Quantity > 999999999999999.9999m || decimal.Round(Quantity, 4) != Quantity
            || (Kind != StockMovementKind.Adjustment && Quantity < 0))
            throw new ArgumentOutOfRangeException(nameof(Quantity), "Quantity must be nonzero numeric(19,4), positive except for adjustments.");
        var valid = Kind switch
        {
            StockMovementKind.Receipt or StockMovementKind.Adjustment => SourceLocationId is null && DestinationLocationId is { } d && d != Guid.Empty,
            StockMovementKind.Issue => DestinationLocationId is null && SourceLocationId is { } s && s != Guid.Empty,
            StockMovementKind.Transfer => SourceLocationId is { } s && s != Guid.Empty
                && DestinationLocationId is { } d && d != Guid.Empty && s != d,
            _ => false
        };
        if (!valid) throw new ArgumentException("Invalid source/destination locations for this movement.");
        ArgumentException.ThrowIfNullOrWhiteSpace(Reason);
        var reason = Reason.Trim();
        if (reason.Length > 200) throw new ArgumentException("Reason must be at most 200 characters.");
        return this with { Reason = reason };
    }
}

/// <summary>Immediately posted, immutable quantity document and idempotency receipt. No draft or valuation.</summary>
public sealed class StockMovement : Entity<Guid>
{
    private StockMovement() { }

    internal StockMovement(StockRequest request, string unit, string evidence)
    {
        Id = request.CommandId;
        Kind = request.Kind;
        ItemId = request.ItemId;
        SourceLocationId = request.SourceLocationId;
        DestinationLocationId = request.DestinationLocationId;
        Quantity = request.Quantity;
        MovementDate = request.MovementDate;
        Reason = request.Reason;
        StockingUnit = unit;
        Evidence = evidence;
    }

    public StockMovementKind Kind { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid? SourceLocationId { get; private set; }
    public Guid? DestinationLocationId { get; private set; }
    public decimal Quantity { get; private set; }
    public DateOnly MovementDate { get; private set; }
    public string Reason { get; private set; } = "";
    public string StockingUnit { get; private set; } = "";
    public int DefinitionVersion { get; private set; } = 1;
    /// <summary>Retained decision trace, master identity labels and pre-movement availability.</summary>
    public string Evidence { get; private set; } = "";

    internal bool Matches(StockRequest request, string actor) =>
        Id == request.CommandId && Kind == request.Kind && ItemId == request.ItemId
        && SourceLocationId == request.SourceLocationId && DestinationLocationId == request.DestinationLocationId
        && Quantity == request.Quantity && MovementDate == request.MovementDate && Reason == request.Reason && CreatedBy == actor;
}
