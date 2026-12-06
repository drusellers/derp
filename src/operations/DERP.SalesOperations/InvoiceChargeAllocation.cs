using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    private static decimal RoundMoney(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    private static async Task AllocateCharges(AccountingSession s, SalesOrder order, Invoice invoice, CancellationToken ct)
    {
        var prior = await s.Receivables.Invoices.Where(i => i.SalesOrderId == order.Id && i.Status != DocumentStatus.Cancelled)
            .Include(i => i.Lines).ToListAsync(ct);
        var billed = prior.SelectMany(i => i.Lines).GroupBy(l => l.SalesOrderLineId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var selected = invoice.Lines.ToDictionary(l => l.SalesOrderLineId, l => l.Quantity);
        var final = order.Lines.All(l => selected.GetValueOrDefault(l.Id) + billed.GetValueOrDefault(l.Id) == l.Quantity);
        var ratio = order.Subtotal > 0 ? invoice.Subtotal / order.Subtotal : invoice.Lines.Sum(l => l.Quantity) / order.Lines.Sum(l => l.Quantity);
        var freight = final ? order.ShippingAmount - prior.Sum(i => i.ShippingAmount)
            : Math.Min(RoundMoney(order.ShippingAmount * ratio), order.ShippingAmount - prior.Sum(i => i.ShippingAmount));
        var components = order.CurrentTaxCalculationId is null ? [] :
            await s.Sales.Taxes.Where(t => t.CalculationId == order.CurrentTaxCalculationId).ToListAsync(ct);
        var allocations = new List<InvoiceTax>();
        foreach (var component in components)
        {
            var remaining = component.Amount - prior.SelectMany(i => i.Taxes).Where(t => t.SalesOrderTaxId == component.Id).Sum(t => t.Amount);
            decimal share;
            if (component.SalesOrderLineId is { } lineId)
            {
                if (!selected.TryGetValue(lineId, out var quantity)) continue;
                var line = order.Lines.Single(l => l.Id == lineId);
                share = billed.GetValueOrDefault(lineId) + quantity == line.Quantity ? remaining : Math.Min(RoundMoney(component.Amount * (quantity / line.Quantity)), remaining);
            }
            else share = final ? remaining : Math.Min(RoundMoney(component.Amount * ratio), remaining);
            allocations.Add(new(invoice.Id, component.Id, share));
        }
        invoice.SetCharges(freight, order.CurrentTaxCalculationId, order.ShipToSnapshotJson, order.BillToSnapshotJson, allocations);
    }

    private async Task<bool> ChargeAccountsValid(AccountingSession s, Invoice invoice, CancellationToken ct)
    {
        var required = new Dictionary<Guid, DERP.GL.AccountType>();
        if (invoice.TaxAmount > 0) required[accounts.TaxPayable] = DERP.GL.AccountType.Liability;
        if (invoice.ShippingAmount > 0) required[accounts.ShippingRevenue] = DERP.GL.AccountType.Revenue;
        if (required.Count == 0) return true;
        if (required.ContainsKey(Guid.Empty) || required.Keys.Any(id => id == accounts.Receivables || id == accounts.Revenue || id == accounts.Cash)
            || invoice.TaxAmount > 0 && invoice.ShippingAmount > 0 && accounts.TaxPayable == accounts.ShippingRevenue) return false;
        var rows = await s.Gl.Accounts.Where(a => required.Keys.Contains(a.Id) && a.IsActive).ToListAsync(ct);
        return rows.Count == required.Count && rows.All(a => a.Type == required[a.Id]);
    }
}
