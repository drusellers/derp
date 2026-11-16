using System.Data;
using DERP.Inventory;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.EdiIntegration;

public sealed record PurchaseOrderPreview(Guid OrderId, string OrderNumber, string Status, Guid VendorId, Guid? PartnerId,
    string? PartnerCode, string? ConfiguredUsage, string? Text, string? Blocker, string VendorLabel);

public sealed class PurchaseOrderX12Preview(NpgsqlDataSource source, PartnerOperations operations, TimeProvider clock)
{
    public async Task<PurchaseOrderPreview?> Read(Guid orderId, CancellationToken ct = default, DateTimeOffset? at = null)
    {
        await operations.Require("ReadPurchaseOrder", orderId, ct);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync(ct);
        await using var vendors = new VendorsDbContext(new DbContextOptionsBuilder<VendorsDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await using var purchasing = new PurchasingDbContext(new DbContextOptionsBuilder<PurchasingDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await using var edi = new EdiDbContext(new DbContextOptionsBuilder<EdiDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await using var inventory = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).Options);
        await vendors.Database.UseTransactionAsync(transaction, ct);
        await purchasing.Database.UseTransactionAsync(transaction, ct);
        await edi.Database.UseTransactionAsync(transaction, ct);
        await inventory.Database.UseTransactionAsync(transaction, ct);
        var order = await purchasing.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) return null;
        await operations.Require("ReadVendor", order.VendorId, ct);
        var vendor = await vendors.Vendors.AsNoTracking().SingleAsync(v => v.Id == order.VendorId, ct);
        var partner = await edi.Partners.AsNoTracking().SingleOrDefaultAsync(p => p.VendorId == order.VendorId, ct);
        var result = new PurchaseOrderPreview(order.Id, order.Number, order.Status.ToString(), order.VendorId, partner?.Id,
            partner?.Code, partner?.Agreement.UsageIndicator, null, null, vendor.Number + " · " + vendor.Name);
        if (partner is null) return result with { Blocker = "Set up this vendor as an EDI trading partner before previewing." };
        await operations.Require("ReadEdiPartner", partner.Id, ct);
        var ids = order.Lines.Select(l => l.ItemId).Distinct().ToArray();
        var units = await inventory.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.StockingUnit, ct);
        foreach (var id in ids) await operations.Require("ReadItem", id, ct);
        try
        {
            var text = Demo850.Build(partner.Profile(), partner.IsActive, order.Number, order.OrderDate,
                order.Lines.Select(l => new Demo850Line(l.LineNumber, l.Quantity, l.UnitCost,
                    units.GetValueOrDefault(l.ItemId) ?? throw new ArgumentException("An order item is missing; a stocking unit cannot be resolved."),
                    l.VendorItemNumber)).ToArray(), at ?? clock.GetUtcNow());
            return result with { Text = text };
        }
        catch (Exception ex) when (ex is ArgumentException or DERP.EDI.X12Exception)
        { return result with { Blocker = ex.Message }; }
    }
}
