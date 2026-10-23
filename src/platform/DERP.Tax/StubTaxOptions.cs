using System.Text.Json;

namespace DERP.Tax;

public sealed record StubTaxExemption(Guid CustomerId, string Reason);

/// <summary>Explicit simulation only; no nexus, legal-rate lookup or certificate verification.</summary>
public static class StubTaxOptions
{
    public const string RatesKey = "Tax:Stub:Rates";
    public const string ShippingKey = "Tax:Stub:ShippingTaxable";
    public const string ExemptionsKey = "Tax:Stub:Exemptions";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static T[] Parse<T>(string? json)
    {
        try { return JsonSerializer.Deserialize<T[]>(string.IsNullOrWhiteSpace(json) ? "[]" : json, Json) ?? throw new ArgumentException("Supply a JSON array."); }
        catch (JsonException ex) { throw new ArgumentException("Invalid simulated tax settings. Supply a JSON array with all required fields.", ex); }
    }

    public static void ValidateRates(IReadOnlyList<StubTaxRate> rates)
    {
        if (rates.Any(r => r is null || string.IsNullOrWhiteSpace(r.Jurisdiction) || string.IsNullOrWhiteSpace(r.TaxType)
            || r.Jurisdiction.Length > 200 || r.TaxType.Length > 100 || r.Rate < 0 || r.Rate > 1 || decimal.Round(r.Rate, 8) != r.Rate)
            || rates.Select(r => (r.Jurisdiction, r.TaxType)).Distinct().Count() != rates.Count)
            throw new ArgumentException("Stub rates require unique jurisdiction/type pairs and rates from zero to one with at most eight decimals.");
    }

    public static void ValidateExemptions(IReadOnlyList<StubTaxExemption> exemptions)
    {
        if (exemptions.Any(e => e is null || e.CustomerId == Guid.Empty || string.IsNullOrWhiteSpace(e.Reason)
            || e.Reason.Length > 500 || e.Reason.Any(char.IsControl))
            || exemptions.Select(e => e.CustomerId).Distinct().Count() != exemptions.Count)
            throw new ArgumentException("Choose each exempt customer once and enter a single-line reason of at most 500 characters.");
    }
}
