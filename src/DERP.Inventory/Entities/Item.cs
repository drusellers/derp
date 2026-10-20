using DERP.Data;

namespace DERP.Inventory;

/// <summary>An item master, not a stock balance or inventory movement.</summary>
public sealed class Item : Entity<Guid>
{
    public const int NumberMaxLength = 50;
    public const int NameMaxLength = 200;

    private Item() { }

    /// <summary>The public number is assigned by PostgreSQL on insert.</summary>
    public Item(string name, decimal standardPrice = 0m, string? description = null, string stockingUnit = "EA")
    {
        Rename(name);
        StockingUnit = NormalizeStockingUnit(stockingUnit);
        ChangeStandardPrice(standardPrice);
        ChangeDescription(description);
        Id = Guid.NewGuid();
    }

    public Item(string number, string name, decimal standardPrice = 0m, string? description = null, string stockingUnit = "EA")
        : this(name, standardPrice, description, stockingUnit)
    {
        ChangeNumber(number);
    }

    /// <summary>Editable public key; empty only until a default-numbered item is inserted.</summary>
    public string Number { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal StandardPrice { get; private set; }
    /// <summary>One immutable stocking unit; quantities are never implicitly converted.</summary>
    public string StockingUnit { get; private set; } = "EA";

    public static string NormalizeStockingUnit(string unit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        var value = unit.Trim().ToUpperInvariant();
        if (value.Length > 10 || !IsLetterOrDigit(value[0])
            || value.Any(c => !IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new ArgumentException("Stocking unit must be an ASCII code of up to 10 characters.", nameof(unit));
        return value;
    }

    public static string NormalizeNumber(string number)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        var normalized = number.Trim().ToUpperInvariant();
        if (normalized.Length > NumberMaxLength || !IsLetterOrDigit(normalized[0])
            || normalized.Any(c => !IsLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new ArgumentException("Item numbers must start with a letter or digit and contain only ASCII letters, digits, '.', '_' or '-' (up to 50 characters).", nameof(number));
        return normalized;
    }

    public void ChangeNumber(string number) => Number = NormalizeNumber(number);

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
            throw new ArgumentException("Item names must be at most 200 characters.", nameof(name));
        Name = trimmed;
    }

    public void ChangeDescription(string? description) =>
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    public void ChangeStandardPrice(decimal standardPrice)
    {
        if (standardPrice < 0 || standardPrice > 999999999999999.9999m
            || decimal.Round(standardPrice, DerpDataDefaults.MoneyScale) != standardPrice)
            throw new ArgumentOutOfRangeException(nameof(standardPrice), "Standard price must be nonnegative and fit numeric(19,4) without rounding.");
        StandardPrice = standardPrice;
    }

    private static bool IsLetterOrDigit(char c) => c is >= 'A' and <= 'Z' or >= '0' and <= '9';
}
