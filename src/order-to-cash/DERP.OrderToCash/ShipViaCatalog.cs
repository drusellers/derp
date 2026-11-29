using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.OrderToCash;

public sealed record ShipViaPolicy(string Id, string Name, [property: JsonRequired] int MaximumCalendarDays,
    IReadOnlyList<string> AllowedServiceIds, bool IsActive = true);
public sealed record ShipViaSelection(ShipViaPolicy Policy, IReadOnlyList<FreightService> Candidates, FreightService Service);

/// <summary>Sales delivery intent, resolved to the cheapest eligible demo offering. No performance scores are invented.</summary>
public static class ShipViaCatalog
{
    public const string Key = "Freight:ShipVia";
    public const string DefaultKey = "Freight:DefaultShipVia";
    public const string DefaultId = "standard";
    public static IReadOnlyList<ShipViaPolicy> Defaults { get; } = Array.AsReadOnly(new[]
    {
        new ShipViaPolicy("standard", "Standard", 3, Array.AsReadOnly(new[] { "one-day", "two-day", "three-day" })),
        new ShipViaPolicy("two-day", "Two Day", 2, Array.AsReadOnly(new[] { "one-day", "two-day" })),
        new ShipViaPolicy("next-day", "Next Day", 1, Array.AsReadOnly(new[] { "one-day" }))
    });

    public static IReadOnlyList<ShipViaPolicy> Parse(string? json)
    {
        if (json is null) return Defaults;
        try
        {
            var policies = JsonSerializer.Deserialize<ShipViaPolicy[]>(json, FreightCatalog.Json)
                ?? throw new ArgumentException("Supply a Ship Via array.");
            Validate(policies);
            return policies;
        }
        catch (JsonException ex) { throw new ArgumentException("Invalid Ship Via configuration.", ex); }
    }

    public static void Validate(IReadOnlyList<ShipViaPolicy> policies)
    {
        bool Id(string? id) => id is { Length: > 0 and <= 50 }
            && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        if (policies is null || policies.Count is < 1 or > 50
            || policies.Any(p => p is null || !Id(p.Id) || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 100
                || p.Name != p.Name.Trim() || p.Name.Any(char.IsControl) || p.MaximumCalendarDays is < 1 or > 365
                || p.AllowedServiceIds is null || p.AllowedServiceIds.Count is < 1 or > 400
                || p.AllowedServiceIds.Any(id => !Id(id)) || p.AllowedServiceIds.Distinct().Count() != p.AllowedServiceIds.Count)
            || policies.Select(p => p.Id).Distinct().Count() != policies.Count || !policies.Any(p => p.IsActive))
            throw new ArgumentException("Supply 1–50 uniquely identified Ship Via options with names, 1–365 maximum calendar days and unique allowed service IDs. Keep at least one active option. IDs use lowercase letters, digits and hyphens (max 50); names fit 100 characters.");
    }

    public static ShipViaSelection Select(IReadOnlyList<ShipViaPolicy> policies, IReadOnlyList<FreightCarrier> carriers, string id)
    {
        Validate(policies);
        var policy = policies.SingleOrDefault(p => p.Id == id && p.IsActive)
            ?? throw new ArgumentException("Choose an active Ship Via option.");
        var candidates = FreightCatalog.Services(carriers)
            .Where(s => policy.AllowedServiceIds.Contains(s.Id) && s.CalendarDays is { } days && days <= policy.MaximumCalendarDays)
            .OrderBy(s => s.Amount).ThenBy(s => s.CalendarDays).ThenBy(s => s.CarrierId, StringComparer.Ordinal)
            .ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0) throw new ArgumentException($"No active carrier service meets Ship Via '{policy.Name}'. Review Ship Via and carrier configuration.");
        return new(policy, candidates, candidates[0]);
    }

    public static void ValidateSetup(IReadOnlyList<ShipViaPolicy> policies, IReadOnlyList<FreightCarrier> carriers, string defaultId)
    {
        Validate(policies);
        FreightCatalog.Validate(carriers);
        var ids = carriers.SelectMany(c => c.Levels).Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        if (policies.Any(p => p.AllowedServiceIds.Any(id => !ids.Contains(id))))
            throw new ArgumentException("Every allowed service ID must exist in the carrier catalog.");
        foreach (var policy in policies.Where(p => p.IsActive)) Select(policies, carriers, policy.Id);
        Select(policies, carriers, defaultId);
    }

    public static ShipViaPolicy? FromReceipt(string requestJson)
    {
        using var document = JsonDocument.Parse(requestJson);
        return document.RootElement.TryGetProperty("Input", out var input)
            && input.TryGetProperty("ShipVia", out var selection) && selection.ValueKind == JsonValueKind.Object
            ? selection.GetProperty("Policy").Deserialize<ShipViaPolicy>() : null;
    }
}
