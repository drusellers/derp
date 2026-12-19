using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace DERP.Inventory;

public sealed record CreateItem(Guid Id, string Name, string? Number = null, decimal StandardPrice = 0,
    string? Description = null, string StockingUnit = "EA");
public sealed record UpdateItem(Guid Id, Guid? ExpectedVersion = null,
    FieldChange<string?> Number = default, FieldChange<string?> Name = default,
    FieldChange<string?> Description = default, decimal? StandardPrice = null, string? StockingUnit = null);
public sealed record ItemListQuery(int Limit = 100, int Offset = 0, string? Search = null);
public sealed record ItemSummary(Guid Id, string Number, string Name, string? Description, decimal StandardPrice, string StockingUnit);
public sealed record SaveItemMeasurements(Guid ItemId, Guid? ProfileId, Guid? ExpectedVersion, decimal Quantity,
    decimal Height, decimal Width, decimal Length, LengthUnit DimensionUnit, decimal Weight, MassUnit WeightUnit);
public sealed record RemoveItemMeasurements(Guid ItemId, Guid ProfileId, Guid ExpectedVersion);
public sealed record RemovedItemMeasurements(Guid RemovedProfileId, Guid ItemId);

/// <summary>Shared master maintenance; no quantity, valuation or document posting.</summary>
public sealed class ItemMasterOperations(InventoryDbContext db, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<ItemSummary>> List(ItemListQuery query, CancellationToken ct = default)
    {
        await Require("ReadItem", Guid.Empty, ct);
        if (query.Limit is < 1 or > 1000 || query.Offset < 0) throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
        var rows = await MatchingItems(query.Search).OrderBy(e => e.Number).ThenBy(e => e.Id).Skip(query.Offset).Take(query.Limit)
            .Select(e => new ItemSummary(e.Id, e.Number, e.Name, e.Description, e.StandardPrice, e.StockingUnit)).ToListAsync(ct);
        foreach (var row in rows) await Require("ReadItem", row.Id, ct);
        return rows.AsReadOnly();
    }

    public async Task<long?> CountForList(string? search, CancellationToken ct = default)
    {
        await Require("ReadItem", Guid.Empty, ct);
        // An aggregate can reveal matches beyond the individually authorized page.
        return await authorizer.IsAllowed("CountItems", Guid.Empty, ct) ? await MatchingItems(search).LongCountAsync(ct) : null;
    }

    private IQueryable<Item> MatchingItems(string? search)
    {
        if (search?.Length > 200) throw new ArgumentException("Search is limited to 200 characters.");
        var term = search?.Trim();
        return db.Items.AsNoTracking().Where(e => term == null || term == "" || e.Number.Contains(term) || e.Name.Contains(term));
    }

    public async Task<Item?> Get(Guid id, CancellationToken ct = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("An item ID is required.");
        await Require("ReadItem", id, ct);
        return await db.Items.AsNoTracking().Include(e => e.MeasurementProfiles).SingleOrDefaultAsync(e => e.Id == id, ct);
    }

    public async Task<Item> GetByNumber(string number, CancellationToken ct = default)
    {
        await Require("ReadItem", Guid.Empty, ct);
        var normalized = Item.NormalizeNumber(number);
        var row = await db.Items.AsNoTracking().Include(e => e.MeasurementProfiles).SingleOrDefaultAsync(e => e.Number == normalized, ct)
            ?? throw new KeyNotFoundException($"Item '{normalized}' was not found.");
        await Require("ReadItem", row.Id, ct);
        return row;
    }

    public async Task<Item> Create(CreateItem request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("A stable new-record UUID is required.");
        await Require("MaintainItem", request.Id, ct);
        var row = new Item(request.Name, request.StandardPrice, request.Description, request.StockingUnit) { Id = request.Id };
        if (request.Number is not null) row.ChangeNumber(request.Number);
        db.Items.Add(row);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Item> Update(UpdateItem request, CancellationToken ct = default)
    {
        if (request.Id == Guid.Empty) throw new ArgumentException("An item ID is required.");
        await Require("MaintainItem", request.Id, ct);
        if (!request.Number.IsSpecified && !request.Name.IsSpecified && !request.Description.IsSpecified
            && request.StandardPrice is null && request.StockingUnit is null) throw new ArgumentException("Supply at least one field to update.");
        var row = await db.Items.SingleOrDefaultAsync(e => e.Id == request.Id, ct) ?? throw new KeyNotFoundException("Item was not found.");
        CheckVersion(row.Version, request.ExpectedVersion);
        if (request.StockingUnit is { } unit && Item.NormalizeStockingUnit(unit) != row.StockingUnit)
            throw new ArgumentException("Stocking unit cannot be changed.");
        var candidate = new Item(request.Name.IsSpecified ? request.Name.Value! : row.Name,
            request.StandardPrice ?? row.StandardPrice, request.Description.IsSpecified ? request.Description.Value : row.Description, row.StockingUnit);
        candidate.ChangeNumber(request.Number.IsSpecified ? request.Number.Value! : row.Number);
        row.ChangeNumber(candidate.Number); row.Rename(candidate.Name);
        row.ChangeDescription(candidate.Description); row.ChangeStandardPrice(candidate.StandardPrice);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<ItemMeasurementProfile> SaveMeasurements(SaveItemMeasurements request, CancellationToken ct = default)
    {
        if (request.ItemId == Guid.Empty) throw new ArgumentException("An item ID is required.");
        await Require("ReadItem", request.ItemId, ct);
        await Require("MaintainItem", request.ItemId, ct);
        var item = await db.Items.Include(i => i.MeasurementProfiles).SingleOrDefaultAsync(i => i.Id == request.ItemId, ct)
            ?? throw new KeyNotFoundException("Item was not found.");
        ItemMeasurementProfile profile;
        if (request.ProfileId is { } id)
        {
            profile = item.MeasurementProfiles.SingleOrDefault(p => p.Id == id)
                ?? throw new KeyNotFoundException("Measurement profile was not found on this item.");
            if (request.ExpectedVersion is null) throw new ArgumentException("Expected profile version is required.");
            CheckVersion(profile.Version, request.ExpectedVersion);
            if (request.Quantity != profile.Quantity) throw new ArgumentException("Represented quantity cannot be changed. Remove the profile and add a new one.");
            profile.ChangeMeasurements(request.Height, request.Width, request.Length, request.DimensionUnit, request.Weight, request.WeightUnit);
        }
        else profile = item.AddPackagedMeasurements(request.Quantity, request.Height, request.Width, request.Length,
            request.DimensionUnit, request.Weight, request.WeightUnit);
        await db.SaveChangesAsync(ct);
        return profile;
    }

    public async Task<RemovedItemMeasurements> RemoveMeasurements(RemoveItemMeasurements request, CancellationToken ct = default)
    {
        if (request.ItemId == Guid.Empty || request.ProfileId == Guid.Empty) throw new ArgumentException("Item and profile IDs are required.");
        await Require("ReadItem", request.ItemId, ct); await Require("MaintainItem", request.ItemId, ct);
        var item = await db.Items.Include(i => i.MeasurementProfiles).SingleOrDefaultAsync(i => i.Id == request.ItemId, ct)
            ?? throw new KeyNotFoundException("Item was not found.");
        var profile = item.MeasurementProfiles.SingleOrDefault(p => p.Id == request.ProfileId)
            ?? throw new KeyNotFoundException("Measurement profile was not found on this item.");
        CheckVersion(profile.Version, request.ExpectedVersion);
        item.RemoveMeasurementProfile(profile.Id);
        await db.SaveChangesAsync(ct);
        return new(profile.Id, item.Id);
    }

    private static void CheckVersion(Guid current, Guid? expected)
    {
        if (expected is { } version && (version == Guid.Empty || current != version))
            throw new DbUpdateConcurrencyException("The record changed. Reload before saving.");
    }
    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException("Item access denied.");
    }
}
