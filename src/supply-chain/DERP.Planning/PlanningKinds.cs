using System.Text.Json.Serialization;

namespace DERP.Planning;

// Keep persisted evidence and API values as the existing names, not enum ordinals.
[JsonConverter(typeof(JsonStringEnumConverter<PlanningSupplyKind>))]
public enum PlanningSupplyKind { OnHand, PurchaseOrderLine, DraftPurchaseIntent }

[JsonConverter(typeof(JsonStringEnumConverter<UnassignedPlanningKind>))]
public enum UnassignedPlanningKind { Demand, Supply }

/// <summary>Batch transport outcomes; preview rows additionally retain their graph-defined outcome IDs.</summary>
public static class BulkRefreshOutcomes
{
    public const string Refreshed = "refreshed";
    public const string Denied = "denied";
    public const string Blocked = "blocked";
    public const string NotFound = "not-found";
    public const string Conflict = "conflict";
    public const string Unknown = "unknown";
    public const string Unattempted = "unattempted";
}
