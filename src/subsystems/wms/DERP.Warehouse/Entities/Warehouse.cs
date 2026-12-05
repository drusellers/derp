using DERP.Data;

namespace DERP.Warehouse;

/// <summary>A physical facility. Stock is held in its bins, not on this master record.</summary>
public sealed class WarehouseFacility : Entity<Guid>
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;

    private WarehouseFacility() { }

    /// <summary>The public code is assigned by PostgreSQL on insert.</summary>
    public WarehouseFacility(string name) : this(Guid.NewGuid(), name) { }

    public WarehouseFacility(Guid id, string name)
    {
        Rename(name);
        Id = id;
        if (Id == Guid.Empty) throw new ArgumentException("A warehouse needs a stable identity.", nameof(id));
        var bin = new Bin(Id, "DEFAULT", "Default bin");
        bins.Add(bin);
        DefaultBinId = bin.Id;
    }

    public WarehouseFacility(string code, string name) : this(name)
    {
        ChangeCode(code);
    }

    /// <summary>Editable public key; empty only until a automatically coded warehouse is inserted.</summary>
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    private readonly List<Bin> bins = [];
    public IReadOnlyCollection<Bin> Bins => bins.AsReadOnly();
    public Guid DefaultBinId { get; private set; }

    public Bin AddBin(string code, string name)
    {
        if (!IsActive) throw new InvalidOperationException("Activate the warehouse before adding a bin.");
        var bin = new Bin(Id, code, name);
        if (bins.Any(b => b.Code == bin.Code)) throw new InvalidOperationException("Bin code already exists in this warehouse.");
        bins.Add(bin);
        return bin;
    }

    public void ChangeDefaultBin(Bin bin)
    {
        ArgumentNullException.ThrowIfNull(bin);
        if (bin.WarehouseId != Id || !bin.IsActive)
            throw new InvalidOperationException("Choose an active bin belonging to this warehouse.");
        DefaultBinId = bin.Id;
    }

    public bool RequirePicking { get; private set; }
    public bool RequirePacking { get; private set; }
    internal void SetExecutionPolicy(bool requirePicking, bool requirePacking)
    {
        RequirePicking = requirePicking;
        RequirePacking = requirePacking;
        Version = Guid.NewGuid();
    }

    public string? AddressJson { get; private set; }
    public WarehouseAddressData? Address() => AddressJson is null ? null
        : global::System.Text.Json.JsonSerializer.Deserialize<WarehouseAddressData>(AddressJson);
    public void SetAddress(WarehouseAddressData? address) => AddressJson = address is null ? null
        : global::System.Text.Json.JsonSerializer.Serialize(address.Normalize());

    /// <summary>Canonical lookup key: uppercase ASCII letters/digits, dots, underscores and hyphens.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var normalized = code.Trim().ToUpperInvariant();
        if (normalized.Length > CodeMaxLength || !IsLetterOrDigit(normalized[0])
            || normalized.Any(c => !IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new ArgumentException("Warehouse codes must start with a letter or digit and contain only ASCII letters, digits, '.', '_' or '-' (up to 50 characters).", nameof(code));
        return normalized;
    }

    public void ChangeCode(string code) => Code = NormalizeCode(code);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new ArgumentException("Warehouse names must be at most 200 characters.", nameof(name));
        Name = trimmed;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;

    private static bool IsLetterOrDigit(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9';
}
