using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class PlanningModule : IModule
{
    internal const string QualifiedKey = "ims.planning";

    public ModuleDefinition Definition { get; } = new("planning", "DERP.Planning", "Planning",
        "Shortage inquiries, available-to-promise calculations and buyer-reviewed purchase proposals.", "subsystems", new("ims", "Inventory Management System"))
    {
        Events = DERP.Planning.PlanningStockEvents.Definitions,
        ScheduledJobs = DERP.Planning.CheckShortagesJob.Contributions,
        Projections = PlanningProjections.All,
        Resources = PlanningResources.All,
        PublicSurfaceReviewed = true,
        Operations = PlanningPublicSurface.Operations,
        BusinessCapabilities = [PlanningPublicSurface.EstimateDraftLinePromise, PlanningPublicSurface.ViewCurrentAvailability],
        Permissions = [.. PlanningPublicSurface.Permissions, new("ims.planning.permissions.record-proposal-stock-change", "Record advisory Stock activity with the consumer service identity.", "RecordProposalStockChange")],
        CliRoots = ["planning"],
        Dependencies = ["DERP.PurchasingOperations", "DERP.Sales", "DERP.Purchasing", "DERP.Stock", "DERP.Vendors", "DERP.Warehouse"]
    };
}
