using DERP.OrderToCash;
using DERP.Sales;

namespace DERP.Web.Pages;

/// <summary>Presentation defaults only; quoting validates all submitted data again.</summary>
public sealed class OrderFreightForms(FreightSettingsOperations settings, IWebHostEnvironment environment,
    IConfiguration configuration, TimeProvider clock)
{
    public async Task<OrderFreightHistory> Load(SalesAccounting workflow, SalesOrder order, OrderDeliveryInput input,
        bool preserve, CancellationToken ct)
    {
        var setup = await settings.Read(environment.EnvironmentName, ct);
        var history = await workflow.FreightHistory(order.Id, ct);
        input.Origins = setup.Locations;
        if (!preserve)
        {
            var current = history.Calculations.SingleOrDefault(f => f.Id == history.CurrentId);
            input.FreightMode = current is not null || order.ShipToId is null ? "simulated" : "manual";
            input.OriginLocationId = current?.OriginLocationId ??
                (Guid.TryParse(configuration[FreightOptions.OriginKey], out var id) ? id : Guid.Empty);
            input.ServiceId = current?.ServiceId ?? configuration[FreightOptions.ServiceKey] ?? SimulatedFreightProvider.DefaultService;
            input.PlannedShipDate = current?.PlannedShipDate ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        }
        return history;
    }
    public static async Task Save(SalesAccounting workflow, Guid orderId, OrderDeliveryInput input, CancellationToken ct)
    {
        if (input.FreightMode == "simulated")
            await workflow.QuoteOrderFreight(input.DeliveryCommandId, orderId, input.OriginLocationId,
                input.ShipToId, input.BillToId, input.ServiceId, input.PlannedShipDate, ct);
        else if (input.FreightMode == "manual")
            await workflow.SetOrderDelivery(input.DeliveryCommandId, orderId, input.ShipToId, input.BillToId,
                input.ShippingAmount ?? throw new ArgumentException("Enter the shipping charge explicitly, including zero."), ct);
        else throw new ArgumentException("Choose simulated or manual freight.");
    }
}
