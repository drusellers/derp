using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.OrderToCash;

public sealed record FreightServiceLevel(string Id, string Name, int? CalendarDays, [property: JsonRequired] decimal Amount, bool IsActive = true);
public sealed record FreightCarrier(string Id, string Name, IReadOnlyList<FreightServiceLevel> Levels, bool IsActive = true);

/// <summary>Demo outbound carrier offerings, separate from Ship Via delivery requirements; not real carrier adapters.</summary>
public static class FreightCatalog
{
    public const string Key = "Freight:Carriers";
    public static IReadOnlyList<FreightCarrier> Defaults { get; } = Array.AsReadOnly(new[]
    {
        new FreightCarrier("demo-express", "Demo Express", Array.AsReadOnly(new[]
        {
            new FreightServiceLevel("one-day", "Next Day", 1, 30m),
            new FreightServiceLevel("two-day", "Two Day", 2, 20m),
            new FreightServiceLevel("three-day", "Three Day", 3, 10m)
        })),
        new FreightCarrier("demo-postal", "Demo Postal", Array.AsReadOnly(new[]
        { new FreightServiceLevel("first-class", "First Class", null, 5m) }))
    });
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static IReadOnlyList<FreightCarrier> Parse(string? json)
    {
        if (json is null) return Defaults;
        try
        {
            var carriers = JsonSerializer.Deserialize<FreightCarrier[]>(json, Json)
                ?? throw new ArgumentException("Supply a carrier array.");
            Validate(carriers);
            return carriers;
        }
        catch (JsonException ex) { throw new ArgumentException("Invalid demo carrier configuration.", ex); }
    }

    public static void Validate(IReadOnlyList<FreightCarrier> carriers)
    {
        bool Id(string? value) => value is { Length: > 0 and <= 50 }
            && value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        bool Name(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 100
            && value == value.Trim() && !value.Any(char.IsControl);
        if (carriers is null || carriers.Count is < 1 or > 20
            || carriers.Any(c => c is null || !Id(c.Id) || !Name(c.Name) || c.Levels is null || c.Levels.Count is < 1 or > 20
                || c.Levels.Any(l => l is null || !Id(l.Id) || !Name(l.Name)
                    || l.CalendarDays is < 1 or > 365 || l.Amount < 0 || l.Amount > 99999999999999999.99m || decimal.Round(l.Amount, 2) != l.Amount))
            || carriers.Select(c => c.Id).Distinct().Count() != carriers.Count
            || carriers.SelectMany(c => c.Levels).GroupBy(l => l.Id).Any(g => g.Count() > 1)
            || !carriers.Any(c => c.IsActive && c.Levels.Any(l => l.IsActive)))
            throw new ArgumentException("Supply 1–20 named demo carriers, each with 1–20 uniquely identified service levels. IDs use lowercase letters, digits and hyphens (max 50). Names fit 100 characters. Charges are nonnegative USD amounts with two decimals. Transit days are 1–365 or blank for no promised delivery date. Keep at least one active carrier/service level.");
    }

    public static IReadOnlyList<FreightService> Services(IReadOnlyList<FreightCarrier> carriers)
    {
        Validate(carriers);
        return carriers.Where(c => c.IsActive).SelectMany(c => c.Levels.Where(l => l.IsActive)
            .Select(l => new FreightService(l.Id, l.Name, l.CalendarDays, l.Amount, c.Id, c.Name))).ToArray();
    }
    public static FreightService Service(IReadOnlyList<FreightCarrier> carriers, string id, string? carrierId = null) =>
        Services(carriers).SingleOrDefault(s => s.Id == id && (carrierId is null || s.CarrierId == carrierId))
        ?? throw new ArgumentException("Choose an active carrier and one of its active service levels.");
}
