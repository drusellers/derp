using DERP.Data;

namespace DERP.Locations;

/// <summary>A flat inventory location master, not a stock balance or movement.</summary>
public sealed class Location : Entity<Guid>
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;

    private Location() { }

    /// <summary>The public code is assigned by PostgreSQL on insert.</summary>
    public Location(string name)
    {
        Rename(name);
        Id = Guid.NewGuid();
    }

    public Location(string code, string name) : this(name)
    {
        ChangeCode(code);
    }

    /// <summary>Editable public key; empty only until a automatically coded location is inserted.</summary>
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public string? AddressJson { get; private set; }
    public LocationAddressData? Address() => AddressJson is null ? null
        : global::System.Text.Json.JsonSerializer.Deserialize<LocationAddressData>(AddressJson);
    public void SetAddress(LocationAddressData? address) => AddressJson = address is null ? null
        : global::System.Text.Json.JsonSerializer.Serialize(address.Normalize());

    /// <summary>Canonical lookup key: uppercase ASCII letters/digits, dots, underscores and hyphens.</summary>
    public static string NormalizeCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var normalized = code.Trim().ToUpperInvariant();
        if (normalized.Length > CodeMaxLength || !IsLetterOrDigit(normalized[0])
            || normalized.Any(c => !IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new ArgumentException("Location codes must start with a letter or digit and contain only ASCII letters, digits, '.', '_' or '-' (up to 50 characters).", nameof(code));
        return normalized;
    }

    public void ChangeCode(string code) => Code = NormalizeCode(code);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new ArgumentException("Location names must be at most 200 characters.", nameof(name));
        Name = trimmed;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;

    private static bool IsLetterOrDigit(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9';
}
