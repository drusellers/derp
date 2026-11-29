using DERP.Data;

namespace DERP.Warehouse;

/// <summary>A stock-holding position with immutable warehouse membership.</summary>
public sealed class Bin : Entity<Guid>
{
    private Bin() { }

    internal Bin(Guid warehouseId, string code, string name)
    {
        if (warehouseId == Guid.Empty) throw new ArgumentException("Choose a warehouse.", nameof(warehouseId));
        Id = Guid.NewGuid();
        WarehouseId = warehouseId;
        ChangeCode(code);
        Rename(name);
    }

    public Guid WarehouseId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public void ChangeCode(string code) => Code = WarehouseFacility.NormalizeCode(code);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > WarehouseFacility.NameMaxLength)
            throw new ArgumentException("Bin names must be at most 200 characters.", nameof(name));
        Name = trimmed;
    }

    public void Deactivate(WarehouseFacility warehouse)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        if (warehouse.Id != WarehouseId) throw new InvalidOperationException("The bin belongs to another warehouse.");
        if (warehouse.DefaultBinId == Id) throw new InvalidOperationException("Choose a replacement default bin first.");
        IsActive = false;
    }

    public void Activate() => IsActive = true;
}
