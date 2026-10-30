using System.Text.Json;
using DERP.Locations;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record OrderFreightHistory(Guid OrderId, Guid? CurrentId, IReadOnlyList<SalesOrderFreightCalculation> Calculations);

public sealed partial class SalesAccounting
{
    public async Task<OrderOperation> QuoteOrderFreight(Guid commandId, Guid orderId, Guid originLocationId,
        Guid shipToId, Guid? billToId, string serviceId, DateOnly plannedShipDate, CancellationToken ct = default)
    {
        var canonical = JsonSerializer.Serialize(new { originLocationId, shipToId, billToId, serviceId, plannedShipDate });
        var input = await Run(async s =>
        {
            await RequirePermission("QuoteOrderFreight", orderId, ct);
            await RequirePermission("ReadLocation", originLocationId, ct);
            await RequirePermission("ReadCustomerAddress", shipToId, ct);
            if (billToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
            var previous = await Previous(s, commandId, orderId, "QuoteOrderFreight", canonical, ct);
            if (previous is not null) return (Previous: previous, OrderVersion: Guid.Empty, OriginVersion: Guid.Empty,
                ShipVersion: Guid.Empty, BillVersion: (Guid?)null, Request: (FreightRequest?)null);
            var order = await s.Sales.SalesOrders.SingleAsync(o => o.Id == orderId, ct);
            var origin = await s.Locations.Locations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == originLocationId, ct);
            var ship = await s.Customers.ShipTos.AsNoTracking().SingleOrDefaultAsync(a => a.Id == shipToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
            var billing = billToId is null ? null : await s.Customers.BillTos.AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == billToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
            Decide("QuoteOrderFreight", ("state", order.Status == OrderStatus.Draft),
                ("addresses", origin is not null && FreightOptions.Ready(origin) && ship is not null && (billToId is null || billing is not null)), ("current", true));
            FreightOptions.Validate(origin!, serviceId);
            if (plannedShipDate == default) throw new ArgumentException("Choose a planned ship date.");
            return (Previous: (OrderOperation?)null, OrderVersion: order.Version, OriginVersion: origin!.Version,
                ShipVersion: ship!.Version, BillVersion: billing?.Version,
                Request: (FreightRequest?)new(commandId, orderId, origin.Address()!, ship.AddressJson, serviceId, plannedShipDate));
        }, ct);
        if (input.Previous is not null) return input.Previous;
        // Providers are called outside automatic database retry loops.
        var result = await (freightProvider ?? new SimulatedFreightProvider()).Quote(input.Request!, ct);
        var expectedService = SimulatedFreightProvider.Service(serviceId);
        if (result is null || result.Provider != "simulated" || result.ProviderVersion != "1" || !result.Simulated
            || result.Currency != "USD" || result.Service != expectedService
            || result.EstimatedDeliveryDate != plannedShipDate.AddDays(expectedService.CalendarDays))
            throw new InvalidOperationException("Invalid simulated freight result; delivery was not changed.");
        return await Run(async s =>
        {
            await RequirePermission("QuoteOrderFreight", orderId, ct);
            await RequirePermission("ReadLocation", originLocationId, ct);
            await RequirePermission("ReadCustomerAddress", shipToId, ct);
            if (billToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
            if (await Previous(s, commandId, orderId, "QuoteOrderFreight", canonical, ct) is { } previous) return previous;
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            var origin = await s.Locations.Locations.FromSqlInterpolated($"SELECT * FROM locations.locations WHERE id = {originLocationId} FOR SHARE").SingleOrDefaultAsync(ct);
            var ship = await s.Customers.ShipTos.FromSqlInterpolated($"SELECT * FROM customers.ship_tos WHERE id = {shipToId} FOR SHARE").SingleOrDefaultAsync(a => a.CustomerId == order.CustomerId && a.IsActive, ct);
            var billing = billToId is null ? null : await s.Customers.BillTos.FromSqlInterpolated($"SELECT * FROM customers.bill_tos WHERE id = {billToId} FOR SHARE").SingleOrDefaultAsync(a => a.CustomerId == order.CustomerId && a.IsActive, ct);
            var evaluation = Decide("QuoteOrderFreight", ("state", order.Status == OrderStatus.Draft),
                ("addresses", origin is not null && FreightOptions.Ready(origin) && ship is not null && (billToId is null || billing is not null)),
                ("current", order.Version == input.OrderVersion && origin?.Version == input.OriginVersion
                    && ship?.Version == input.ShipVersion && billing?.Version == input.BillVersion
                    && origin?.Address() == input.Request!.Origin
                    && ship?.AddressJson == input.Request.DestinationJson));
            order.SetDelivery(shipToId, billToId, ship!.AddressJson, billing?.AddressJson, result.Service.Amount);
            s.Sales.FreightCalculations.Add(new(commandId, orderId, originLocationId, shipToId,
                result.Provider, result.ProviderVersion, serviceId, result.Service.Name, result.Service.CalendarDays,
                result.Service.Amount, plannedShipDate, result.EstimatedDeliveryDate, origin!.Code, origin.Name,
                origin.AddressJson!, ship.AddressJson,
                JsonSerializer.Serialize(new { Input = input.Request, input.OrderVersion, input.OriginVersion, input.ShipVersion, input.BillVersion }),
                JsonSerializer.Serialize(result)));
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
            await RequirePermission("ReadLocation", row.OriginLocationId, ct);
            await RequirePermission("ReadCustomerAddress", row.DestinationId, ct);
        }
        return new OrderFreightHistory(orderId, order.CurrentFreightCalculationId, rows);
    }, ct);
}
