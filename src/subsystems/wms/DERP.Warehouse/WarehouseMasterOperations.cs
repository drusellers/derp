using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse;

public sealed record CreateWarehouse(Guid Id, string Name, string? Code = null, WarehouseAddressData? Address = null, bool IsActive = true);
public sealed record UpdateWarehouse(Guid Id, Guid? ExpectedVersion = null, FieldChange<string?> Code = default,
    FieldChange<string?> Name = default, FieldChange<WarehouseAddressData?> Address = default, bool? IsActive = null);
public sealed record WarehouseListQuery(bool IncludeInactive = false, int Limit = 100, int Offset = 0, string? Search = null);
public sealed record WarehouseSummary(Guid Id, string Code, string Name, bool IsActive);

public sealed class WarehouseMasterOperations(WarehouseDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<WarehouseSummary>> List(WarehouseListQuery query, CancellationToken ct = default)
    {
        await Require("ReadWarehouse", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0 || query.Search?.Length > 200) throw new ArgumentException("Invalid warehouse query bounds.");
        var term = query.Search?.Trim();
        var rows = await db.Warehouses.AsNoTracking().Where(w => query.IncludeInactive || w.IsActive)
            .Where(w => term == null || term == "" || w.Code.Contains(term) || w.Name.Contains(term))
            .OrderBy(w => w.Code).ThenBy(w => w.Id).Skip(query.Offset).Take(query.Limit)
            .Select(w => new WarehouseSummary(w.Id, w.Code, w.Name, w.IsActive)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadWarehouse", row.Id, ct);
        return rows.AsReadOnly();
    }
    public async Task<WarehouseFacility?> Get(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("A warehouse ID is required.");
        await Require("ReadWarehouse", id, ct);
        return await db.Warehouses.AsNoTracking().SingleOrDefaultAsync(w => w.Id == id, ct);
    }
    public async Task<WarehouseFacility> GetByCode(string code, CancellationToken ct = default)
    {
        await Require("ReadWarehouse", Guid.Empty, ct);
        var normalized = WarehouseFacility.NormalizeCode(code);
        var row = await db.Warehouses.AsNoTracking().SingleOrDefaultAsync(w => w.Code == normalized, ct)
            ?? throw new KeyNotFoundException($"Warehouse '{normalized}' was not found.");
        await Require("ReadWarehouse", row.Id, ct);
        return row;
    }
    public async Task<WarehouseFacility> Create(CreateWarehouse request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A stable new-record UUID is required.");
        await Require("MaintainWarehouse", request.Id, ct);
        var row = new WarehouseFacility(request.Id, request.Name);
        if (request.Code is not null) row.ChangeCode(request.Code);
        row.SetAddress(request.Address);
        if (!request.IsActive) row.Deactivate();
        db.Warehouses.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }
    public async Task<WarehouseFacility> Update(UpdateWarehouse request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A warehouse ID is required.");
        await Require("MaintainWarehouse", request.Id, ct);
        if (!request.Code.IsSpecified && !request.Name.IsSpecified && !request.Address.IsSpecified && request.IsActive is null)
            throw new ArgumentException("Supply at least one field to update.");
        var row = await db.Warehouses.SingleOrDefaultAsync(w => w.Id == request.Id, ct) ?? throw new KeyNotFoundException("Warehouse was not found.");
        if (request.ExpectedVersion is { } version && (version == Guid.Empty || row.Version != version)) throw new DbUpdateConcurrencyException("The warehouse changed. Reload it.");
        var candidate = new WarehouseFacility(request.Name.IsSpecified ? request.Name.Value! : row.Name);
        candidate.ChangeCode(request.Code.IsSpecified ? request.Code.Value! : row.Code);
        candidate.SetAddress(request.Address.IsSpecified ? request.Address.Value : row.Address());
        row.ChangeCode(candidate.Code); row.Rename(candidate.Name); row.SetAddress(candidate.Address());
        if (request.IsActive is true) row.Activate(); else if (request.IsActive is false) row.Deactivate();
        await db.SaveChangesAsync(ct);
        return row;
    }
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Warehouse access denied.");
    }
}
