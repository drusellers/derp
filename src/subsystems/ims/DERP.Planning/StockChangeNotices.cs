using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;
using DERP.Stock;

namespace DERP.Planning;

/// <summary>Retained advisory activity, never a complete freshness certification or refresh command.</summary>
public sealed class ProposalStockChangeNotice
{
    public Guid Id { get; private set; }
    public Guid ScopeId { get; private set; }
    public Guid EventId { get; private set; }
    public string SubscriptionKey { get; private set; } = "";
    public Guid MovementId { get; private set; }
    public string EventType { get; private set; } = "";
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public string RecordedBy { get; private set; } = "";
    public Guid? ObservedByRefreshId { get; private set; }
    public DateTimeOffset? ObservedAt { get; private set; }
}
public sealed record ProposalStockChangeSummary(long Total, long Unobserved, IReadOnlyList<ProposalStockChangeNotice> Notices)
{
    public static ProposalStockChangeSummary Empty { get; } = new(0, 0, []);
}
public sealed record ProposalStockChangeRecorded(Guid NoticeId, Guid SourceEventId, Guid MovementId, Guid ItemId,
    Guid WarehouseId, Guid? ObservedByRefreshId) : IIntegrationEvent;

public static class PlanningStockEvents
{
    public const string Recorded = "derp.ims.planning.proposal-stock-change-recorded.v1";
    public static string Subscription(string type) => type switch
    {
        StockEvents.Received => "ims.planning.stock-received.v1", StockEvents.Issued => "ims.planning.stock-issued.v1",
        StockEvents.Adjusted => "ims.planning.stock-adjusted.v1", StockEvents.Transferred => "ims.planning.stock-transferred.v1",
        _ => throw new ArgumentException("Unsupported Stock fact contract.")
    };
    public static IReadOnlyList<ModuleEventDefinition> Definitions { get; } = Array.AsReadOnly(new[] { StockEvents.Received, StockEvents.Issued, StockEvents.Adjusted, StockEvents.Transferred }
        .Select(type => ModuleEvent.Consumes<StockMovementFact, PlanningStockChangeHandler>(type, Subscription(type)))
        .Append(ModuleEvent.Publishes<ProposalStockChangeRecorded>(Recorded, "Proposal stock activity recorded", "An advisory Stock notice for an already existing proposal scope; no automatic refresh or buying.",
            "ims.planning.stock-notice", ["ims.planning.stock-notice", "ims.inventory.item", "wms.warehouse", "wms.stock.movement"])).ToArray());
}
