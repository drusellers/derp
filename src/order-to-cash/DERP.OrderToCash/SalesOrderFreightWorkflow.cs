using System.Text.Json;
using DERP.Warehouse;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record OrderFreightHistory(Guid OrderId, Guid? CurrentId, IReadOnlyList<SalesOrderFreightCalculation> Calculations);

public sealed partial class SalesAccounting
{
    public async Task<OrderOperation> QuoteOrderFreight(Guid commandId, Guid orderId, Guid originWarehouseId,
        Guid shipToId, Guid? billToId, string serviceId, DateOnly plannedShipDate, CancellationToken ct = default, string? carrierId = null, string? shipViaId = null)
    {
        if (shipViaId is not null && (!string.IsNullOrEmpty(serviceId) || carrierId is not null))
            throw new ArgumentException("Select Ship Via or a direct carrier/service, not both.");
        var canonical = shipViaId is not null
            ? JsonSerializer.Serialize(new { originWarehouseId, shipToId, billToId, shipViaId, plannedShipDate })
            : carrierId is null
            ? JsonSerializer.Serialize(new { originWarehouseId, shipToId, billToId, serviceId, plannedShipDate })
            : JsonSerializer.Serialize(new { originWarehouseId, shipToId, billToId, serviceId, plannedShipDate, carrierId });
        ShipViaSelection? Route() => shipViaId is null ? null : ShipViaCatalog.Select(
            shipViaCatalog?.Invoke() ?? ShipViaCatalog.Defaults, freightCatalog?.Invoke() ?? FreightCatalog.Defaults, shipViaId);
        FreightService DirectSelection() => FreightCatalog.Service(freightCatalog?.Invoke() ?? FreightCatalog.Defaults, serviceId, carrierId);
        var input = await Run(async s =>
        {
            await RequirePermission("QuoteOrderFreight", orderId, ct);
            await RequirePermission("ReadWarehouse", originWarehouseId, ct);
            await RequirePermission("ReadCustomerAddress", shipToId, ct);
            if (billToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
            var previous = await Previous(s, commandId, orderId, "QuoteOrderFreight", canonical, ct);
            if (previous is not null) return (Previous: previous, OrderVersion: Guid.Empty, OriginVersion: Guid.Empty,
                ShipVersion: Guid.Empty, BillVersion: (Guid?)null, Request: (FreightRequest?)null);
            var order = await s.Sales.SalesOrders.SingleAsync(o => o.Id == orderId, ct);
            var origin = await s.Warehouses.Warehouses.AsNoTracking().SingleOrDefaultAsync(l => l.Id == originWarehouseId, ct);
            var ship = await s.Customers.ShipTos.AsNoTracking().SingleOrDefaultAsync(a => a.Id == shipToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
            var billing = billToId is null ? null : await s.Customers.BillTos.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == billToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
            var route = Route();
            var selected = route?.Service ?? DirectSelection();
            Decide("QuoteOrderFreight", ("state", order.Status == OrderStatus.Draft),
                ("addresses", origin is not null && FreightOptions.Ready(origin) && ship is not null && (billToId is null || billing is not null)), ("current", true), ("service", true));
            if (!FreightOptions.Ready(origin!)) throw new ArgumentException("Choose an active, addressed origin.");
            if (plannedShipDate == default) throw new ArgumentException("Choose a planned ship date.");
            return (Previous: (OrderOperation?)null, OrderVersion: order.Version, OriginVersion: origin!.Version,
                ShipVersion: ship!.Version, BillVersion: billing?.Version,
                Request: (FreightRequest?)new(commandId, orderId, origin.Address()!, ship.AddressJson, selected.Id, plannedShipDate, selected, route));
        }, ct);
        if (input.Previous is not null) return input.Previous;
        // Providers are called outside automatic database retry loops.
        var result = await (freightProvider ?? new SimulatedFreightProvider()).Quote(input.Request!, ct);
        var expectedService = input.Request!.Selection!;
        if (result is null || result.Provider != "simulated" || result.ProviderVersion != "2" || !result.Simulated
            || result.Currency != "USD" || result.Service != expectedService
            || result.EstimatedDeliveryDate != (expectedService.CalendarDays is { } days ? plannedShipDate.AddDays(days) : (DateOnly?)null))
            throw new InvalidOperationException("Invalid simulated freight result; delivery was not changed.");
        return await Run(async s =>
        {
            await RequirePermission("QuoteOrderFreight", orderId, ct);
            await RequirePermission("ReadWarehouse", originWarehouseId, ct);
            await RequirePermission("ReadCustomerAddress", shipToId, ct);
            if (billToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
            if (await Previous(s, commandId, orderId, "QuoteOrderFreight", canonical, ct) is { } previous) return previous;
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            var origin = await s.Warehouses.Warehouses.FromSqlInterpolated($"SELECT * FROM warehouse.warehouses WHERE id = {originWarehouseId} FOR SHARE").SingleOrDefaultAsync(ct);
            var ship = await s.Customers.ShipTos.FromSqlInterpolated($"SELECT * FROM customers.ship_tos WHERE id = {shipToId} FOR SHARE").SingleOrDefaultAsync(a => a.CustomerId == order.CustomerId && a.IsActive, ct);
            var billing = billToId is null ? null : await s.Customers.BillTos.FromSqlInterpolated($"SELECT * FROM customers.bill_tos WHERE id = {billToId} FOR SHARE").SingleOrDefaultAsync(a => a.CustomerId == order.CustomerId && a.IsActive, ct);
            var currentRoute = Route();
            var currentService = currentRoute?.Service ?? DirectSelection();
            var evaluation = Decide("QuoteOrderFreight", ("state", order.Status == OrderStatus.Draft),
                ("service", currentService == expectedService
                    && JsonSerializer.Serialize(currentRoute) == JsonSerializer.Serialize(input.Request!.ShipVia)),
                ("addresses", origin is not null && FreightOptions.Ready(origin) && ship is not null && (billToId is null || billing is not null)),
                ("current", order.Version == input.OrderVersion && origin?.Version == input.OriginVersion
                    && ship?.Version == input.ShipVersion && billing?.Version == input.BillVersion
                    && origin?.Address() == input.Request!.Origin
                    && ship?.AddressJson == input.Request.DestinationJson));
            order.SetDelivery(shipToId, billToId, ship!.AddressJson, billing?.AddressJson, result.Service.Amount);
            s.Sales.FreightCalculations.Add(new(commandId, orderId, originWarehouseId, shipToId,
                result.Provider, result.ProviderVersion, result.Service.Id, result.Service.Name, result.Service.CalendarDays,
                result.Service.Amount, plannedShipDate, result.EstimatedDeliveryDate, origin!.Code, origin.Name,
                origin.AddressJson!, ship.AddressJson,
                JsonSerializer.Serialize(new { Input = input.Request, input.OrderVersion, input.OriginVersion, input.ShipVersion, input.BillVersion }),
                JsonSerializer.Serialize(result), result.Service.CarrierId, result.Service.CarrierName));
            order.ApplyFreight(commandId);
            await s.Sales.SaveChangesAsync(ct);
            return await Record(s, commandId, orderId, "QuoteOrderFreight", canonical, order.Status, order.Status, evaluation, ct);
        }, ct);
    }

    public Task<OrderFreightHistory> FreightHistory(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        await RequirePermission("ReadOrderFreight", orderId, ct);
        var order = await s.Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == orderId, ct);
        var rows = await s.Sales.FreightCalculations.AsNoTracking().Where(f => f.SalesOrderId == orderId).OrderBy(f => f.CreatedAt).ThenBy(f => f.Id).ToListAsync(ct);
        foreach (var row in rows)
        {
            await RequirePermission("ReadWarehouse", row.OriginWarehouseId, ct);
            await RequirePermission("ReadCustomerAddress", row.DestinationId, ct);
        }
        return new OrderFreightHistory(orderId, order.CurrentFreightCalculationId, rows);
    }, ct);
}
