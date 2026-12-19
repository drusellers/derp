using DERP.Abstractions.Runtime;
using DERP.Planning;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.MasterRecords;

public sealed record ItemAvailabilityView(string Unit, ItemAvailability? Availability);

public sealed class ItemAvailabilityWidget(AvailableToPromiseInquiry inquiry, RequestDataLoader reads)
    : IWidgetLoader<IItemScreenContext, ItemAvailabilityView>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<IItemScreenContext, ItemAvailabilityView, ItemAvailabilityWidget>(
            "planning.item-availability", "Available to promise", "DERP.Planning",
            "/Views/EntityRecords/Widgets/_ItemAvailability.cshtml", "ReadItem", ["main"],
            c => c.Item.Id, requiredFeature: "inventory", usage: WidgetUsageDefinition.Display);

    public async Task<ItemAvailabilityView> LoadAsync(IItemScreenContext context, CancellationToken ct)
    {
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Browser, OperationHost.Server);
        try
        {
            var item = context.Item;
            var availability = await reads.GetAsync(Definition.Key, item.Id, Definition.Permission, item.Id,
                token => inquiry.ReadCurrent(item.Id, token), ct);
            return new(item.StockingUnit, availability);
        }
        catch (UnauthorizedAccessException)
        {
            return new(context.Item.StockingUnit, null);
        }
    }
}
