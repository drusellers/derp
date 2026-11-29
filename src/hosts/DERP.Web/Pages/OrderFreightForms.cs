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
        input.Origins = setup.Warehouses;
        input.ShipViaOptions = ShipViaCatalog.Parse(configuration[ShipViaCatalog.Key]);
        input.Carriers = FreightCatalog.Parse(configuration[FreightCatalog.Key]);
        if (!preserve)
        {
            var current = history.Calculations.SingleOrDefault(f => f.Id == history.CurrentId);
            input.FreightMode = "simulated";
            input.ShipViaId = (current is null ? null : ShipViaCatalog.FromReceipt(current.RequestJson)?.Id)
                ?? configuration[ShipViaCatalog.DefaultKey] ?? ShipViaCatalog.DefaultId;
            input.OriginWarehouseId = current?.OriginWarehouseId ??
                (Guid.TryParse(configuration[FreightOptions.OriginKey], out var id) ? id
                    : setup.Warehouses.Count(w => w.Ready) == 1 ? setup.Warehouses.Single(w => w.Ready).Id : Guid.Empty);
            input.ServiceId = current?.ServiceId ?? configuration[FreightOptions.ServiceKey] ?? SimulatedFreightProvider.DefaultService;
            input.CarrierId = current?.CarrierId ?? FreightCatalog.Services(input.Carriers)
                .SingleOrDefault(s => s.Id == input.ServiceId)?.CarrierId ?? "";
            input.PlannedShipDate = current?.PlannedShipDate ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        }
        return history;
    }
    public static async Task Save(SalesAccounting workflow, Guid orderId, OrderDeliveryInput input, CancellationToken ct)
    {
        if (input.FreightMode != "simulated") throw new ArgumentException("Select Ship Via. External freight amounts use the delivery API.");
        ArgumentException.ThrowIfNullOrWhiteSpace(input.ShipViaId);
        await workflow.QuoteOrderFreight(input.DeliveryCommandId, orderId, input.OriginWarehouseId,
            input.ShipToId, input.BillToId, "", input.PlannedShipDate, ct, shipViaId: input.ShipViaId);
    }
}
