using System.Text.Json;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record DraftOrderImportLine(Guid ItemId, string ItemNumber, string StockingUnit, decimal Quantity, decimal UnitPrice);

public sealed partial class SalesAccounting
{
    public static decimal ValidateImportedLines(IReadOnlyList<DraftOrderImportLine> lines)
    {
        if (lines.Count is < 1 or > 200) throw new ArgumentException("Supply 1–200 reviewed order lines.");
        try
        {
            decimal subtotal = 0;
            foreach (var line in lines)
            {
                if (!LineValuesValid(line.Quantity, line.UnitPrice))
                    throw new ArgumentException("Imported quantities and prices must fit numeric(19,4) without rounding.");
                subtotal += decimal.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero);
                if (subtotal > 99999999999999999.99m) throw new OverflowException();
            }
            return subtotal;
        }
        catch (OverflowException) { throw new ArgumentException("The imported order total exceeds numeric(19,2)."); }
    }

    /// <summary>Atomic draft creation for reviewed external orders. Stable command IDs fence duplicate source orders.
    /// Source validation runs inside the same transaction; business modules remain unaware of source formats.</summary>
    public Task<Guid> CreateImportedDraft(Guid commandId, Guid customerId, DateOnly date, string purchaseOrderNumber,
        string sourceFingerprint, IReadOnlyList<DraftOrderImportLine> lines,
        Func<Microsoft.EntityFrameworkCore.DbContext, CancellationToken, Task> validateSource,
        CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("CreateOrder", customerId, ct);
        await RequirePermission("AddOrderLine", commandId, ct);
        await RequirePermission("ReadCustomer", customerId, ct);
        await RequirePermission("ReadOrder", commandId, ct);
        foreach (var id in lines.Select(l => l.ItemId).Distinct()) await RequirePermission("ReadItem", id, ct);
        await validateSource(session.Sales, ct);
        var request = JsonSerializer.Serialize(new { customerId, date, purchaseOrderNumber, sourceFingerprint, lines });
        var previous = await Previous(session, commandId, commandId, "CreateOrder", request, ct);
        if (previous is not null) return previous.SalesOrderId;
        _ = ValidateImportedLines(lines);
        if (string.IsNullOrWhiteSpace(sourceFingerprint))
            throw new ArgumentException("Supply 1–200 reviewed lines and a source fingerprint.");
        if (!await session.Customers.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, ct))
            throw new ArgumentException("Choose an active customer.");
        var order = new SalesOrder(customerId, date, purchaseOrderNumber) { Id = commandId };
        foreach (var line in lines)
        {
            if (!LineValuesValid(line.Quantity, line.UnitPrice)
                || !await session.Inventory.Items.AnyAsync(i => i.Id == line.ItemId
                    && i.Number == line.ItemNumber && i.StockingUnit == line.StockingUnit, ct))
                throw new ArgumentException("An item or stocking unit changed, or line values are invalid. Upload and review again.");
            order.AddLine(line.ItemId, line.Quantity, line.UnitPrice);
        }
        var evaluation = Decide("CreateOrder", ("valid", commandId != Guid.Empty && date != default), ("customer", true));
        session.Sales.Add(order);
        await session.Sales.SaveChangesAsync(ct);
        await CaptureTerms(session, order, ct);
        await Record(session, commandId, commandId, "CreateOrder", request, order.Status, order.Status, evaluation, ct);
        return commandId;
    }, ct);
}
