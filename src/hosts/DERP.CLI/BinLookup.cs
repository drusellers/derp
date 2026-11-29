using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private static async Task<Guid> BinAsync(WarehouseDbContext db, Guid warehouseId, string? code, CancellationToken ct)
    {
        if (code is null)
            return await db.Warehouses.Where(w => w.Id == warehouseId).Select(w => w.DefaultBinId).SingleAsync(ct);
        var key = WarehouseFacility.NormalizeCode(code);
        return await db.Bins.Where(b => b.WarehouseId == warehouseId && b.Code == key).Select(b => (Guid?)b.Id).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException("Bin was not found in this warehouse.");
    }
}
