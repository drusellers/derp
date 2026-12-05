using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Sales;
using DERP.Tax;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record OrderTaxHistory(SalesOrder Order, IReadOnlyList<SalesOrderTaxCalculation> Calculations, IReadOnlyList<SalesOrderTax> Taxes);

public sealed partial class SalesAccounting
{
    public Task<OrderOperation> SetOrderDelivery(Guid commandId, Guid orderId, Guid shipToId, Guid? billToId,
        decimal shippingAmount, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("SetOrderDelivery", orderId, ct);
        await RequirePermission("ReadCustomerAddress", shipToId, ct);
        if (billToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
        var request = JsonSerializer.Serialize(new { shipToId, billToId, ShippingAmount = Normalize(shippingAmount) });
        if (await Previous(s, commandId, orderId, "SetOrderDelivery", request, ct) is { } previous) return previous;
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException("Sales order was not found.");
        var shipTo = await s.Customers.ShipTos.SingleOrDefaultAsync(a => a.Id == shipToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
        var billTo = billToId is null ? null : await s.Customers.BillTos.SingleOrDefaultAsync(a => a.Id == billToId && a.CustomerId == order.CustomerId && a.IsActive, ct);
        var evaluation = Decide("SetOrderDelivery", ("state", order.Status == OrderStatus.Draft),
            ("addresses", shipTo is not null && (billToId is null || billTo is not null)),
            ("values", shippingAmount >= 0 && shippingAmount <= 99999999999999999.99m && decimal.Round(shippingAmount, 2) == shippingAmount));
        order.SetDelivery(shipToId, billToId, shipTo!.AddressJson, billTo?.AddressJson, shippingAmount);
        await s.Sales.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, "SetOrderDelivery", request, order.Status, order.Status, evaluation, ct);
    }, ct);

    public async Task<OrderOperation> CalculateOrderTax(Guid commandId, Guid orderId, CancellationToken ct = default)
    {
        // Prepare in one snapshot, call provider outside database transactions, then compare-and-apply.
        var input = await Run(async s =>
        {
            await RequirePermission("CalculateOrderTax", orderId, ct);
            if (await Previous(s, commandId, orderId, "CalculateOrderTax", "", ct) is { } previous)
                return (Order: (SalesOrder?)null, Request: (TaxRequest?)null, Previous: (OrderOperation?)previous);
            var order = await s.Sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId, ct)
                ?? throw new KeyNotFoundException("Sales order was not found.");
            Decide("CalculateOrderTax", ("state", order.Status == OrderStatus.Draft),
                ("inputs", order.TaxRequired && order.ShipToId is not null && order.Lines.Count > 0), ("current", true));
            await AuthorizeTaxAddresses(order, ct);
            return (Order: (SalesOrder?)order, Request: (TaxRequest?)TaxInput(order, commandId), Previous: (OrderOperation?)null);
        }, ct);
        if (input.Previous is not null) return input.Previous;
        var provider = taxProvider ?? StubTaxProvider.FromJson(null);
        TaxResult result;
        try
        {
            result = await provider.Calculate(input.Request!, ct); // Never replay a network call inside automatic transaction retries.
            ValidateTaxResult(input.Request!, result);
        }
        catch (OperationCanceledException) { throw; }
        catch (TaxProviderException) { throw; }
        catch (Exception ex) { throw new TaxProviderException("Tax provider failed or returned invalid results; no calculation was applied.", ex); }
        return await Run(async s =>
        {
            await RequirePermission("CalculateOrderTax", orderId, ct);
            if (await Previous(s, commandId, orderId, "CalculateOrderTax", "", ct) is { } previous) return previous;
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            await AuthorizeTaxAddresses(order, ct);
            var evaluation = Decide("CalculateOrderTax", ("state", order.Status == OrderStatus.Draft),
                ("inputs", order.TaxRequired && order.ShipToId is not null && order.Lines.Count > 0), ("current", order.Version == input.Order!.Version));
            var total = result.Components.Sum(c => c.Amount);
            s.Sales.TaxCalculations.Add(new SalesOrderTaxCalculation(commandId, orderId, result.Provider, result.ProviderVersion,
                result.ProviderCalculationId, result.Simulated, JsonSerializer.Serialize(input.Request), JsonSerializer.Serialize(result),
                Fingerprint(input.Request!), total));
            foreach (var component in result.Components)
                s.Sales.Taxes.Add(new SalesOrderTax(orderId, commandId, component.LineReference == "shipping" ? null : Guid.Parse(component.LineReference),
                    component.Jurisdiction, component.TaxType, component.TaxableAmount, component.Rate, component.Amount));
            order.ApplyTax(commandId, total);
            await s.Sales.SaveChangesAsync(ct);
            return await Record(s, commandId, orderId, "CalculateOrderTax", "", order.Status, order.Status, evaluation, ct);
        }, ct);
    }

    public Task<OrderTaxHistory> TaxHistory(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        await RequirePermission("ReadOrderTax", orderId, ct);
        var order = await s.Sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException("Sales order was not found.");
        await AuthorizeTaxAddresses(order, ct);
        return new OrderTaxHistory(order, await s.Sales.TaxCalculations.AsNoTracking().Where(t => t.SalesOrderId == orderId).OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).ToListAsync(ct),
            await s.Sales.Taxes.AsNoTracking().Where(t => t.SalesOrderId == orderId).OrderBy(t => t.Id).ToListAsync(ct));
    }, ct);

    private async Task AuthorizeTaxAddresses(SalesOrder order, CancellationToken ct)
    {
        if (order.ShipToId is { } ship) await RequirePermission("ReadCustomerAddress", ship, ct);
        if (order.BillToId is { } bill) await RequirePermission("ReadCustomerAddress", bill, ct);
    }
    private static TaxRequest TaxInput(SalesOrder order, Guid commandId)
    {
        TaxAddress Address(string json) => JsonSerializer.Deserialize<TaxAddress>(json)!;
        var lines = order.Lines.OrderBy(l => l.Id).Select(l => new TaxLine(l.Id.ToString(), l.Quantity, l.UnitPrice,
            decimal.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero))).ToList();
        lines.Add(new("shipping", 1, order.ShippingAmount, order.ShippingAmount, true));
        return new(commandId, order.Id, order.CustomerId, order.OrderDate, "USD", Address(order.ShipToSnapshotJson!),
            order.BillToSnapshotJson is null ? null : Address(order.BillToSnapshotJson), lines);
    }
    private static string Fingerprint(TaxRequest request) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))));
    private static void ValidateTaxResult(TaxRequest request, TaxResult result)
    {
        if (result is null || string.IsNullOrWhiteSpace(result.Provider) || string.IsNullOrWhiteSpace(result.ProviderVersion)
            || string.IsNullOrWhiteSpace(result.ProviderCalculationId) || result.Provider.Length > 200 || result.ProviderVersion.Length > 100
            || result.ProviderCalculationId.Length > 500 || string.IsNullOrWhiteSpace(result.EvidenceJson) || result.EvidenceJson.Length > 1_000_000 || result.Components is null || result.Components.Count is < 1 or > 10000
            || result.Components.Any(c => c is null || !request.Lines.Any(l => l.Reference == c.LineReference)
                || string.IsNullOrWhiteSpace(c.Jurisdiction) || string.IsNullOrWhiteSpace(c.TaxType) || c.Jurisdiction.Length > 200 || c.TaxType.Length > 100 || c.Amount < 0
                || c.Amount > 99999999999999999.99m || decimal.Round(c.Amount, 2) != c.Amount
                || c.Rate < 0 || c.Rate > 1 || decimal.Round(c.Rate, 8) != c.Rate || c.TaxableAmount < 0
                || c.TaxableAmount > request.Lines.Single(l => l.Reference == c.LineReference).Amount || decimal.Round(c.TaxableAmount, 2) != c.TaxableAmount)
            || result.Components.Select(c => (c.LineReference, c.Jurisdiction, c.TaxType)).Distinct().Count() != result.Components.Count
            || request.Lines.Any(l => !result.Components.Any(c => c.LineReference == l.Reference)))
            throw new InvalidOperationException("Tax provider returned an incomplete or invalid calculation; order was not changed.");
    }
}
