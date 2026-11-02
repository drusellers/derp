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
            || r.Jurisdiction.Length > 200 || r.TaxType.Length > 100 || r.Rate < 0 || r.Rate > 1 || decimal.Round(r.Rate, 8) != r.Rate
            || (r.CountryCode is null) != (r.Region is null)
            || (r.CountryCode is not null && (!Code(r.CountryCode) || !Code(r.Region!))))
            || rates.Select(r => (r.Jurisdiction, r.TaxType, r.CountryCode, r.Region)).Distinct().Count() != rates.Count
            || rates.Where(r => r.CountryCode is null).Any(global => rates.Any(r => r.CountryCode is not null
                && r.Jurisdiction == global.Jurisdiction && r.TaxType == global.TaxType)))
            throw new ArgumentException("Stub rates require unique jurisdiction/type/destination pairs, rates from zero to one with at most eight decimals, and either no destination or both uppercase two-letter country and region codes.");
    }

    private static bool Code(string value) => value.Length == 2 && value.All(c => c is >= 'A' and <= 'Z');

    public static void ValidateExemptions(IReadOnlyList<StubTaxExemption> exemptions)
    {
        if (exemptions.Any(e => e is null || e.CustomerId == Guid.Empty || string.IsNullOrWhiteSpace(e.Reason)
            || e.Reason.Length > 500 || e.Reason.Any(char.IsControl))
            || exemptions.Select(e => e.CustomerId).Distinct().Count() != exemptions.Count)
            throw new ArgumentException("Choose each exempt customer once and enter a single-line reason of at most 500 characters.");
    }
}
