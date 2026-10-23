using System.Text.Json;

namespace DERP.Tax;

public sealed record TaxAddress(string Name, string Line1, string? Line2, string City, string Region, string PostalCode, string CountryCode);
public sealed record TaxLine(string Reference, decimal Quantity, decimal UnitPrice, decimal Amount, bool IsShipping = false, string? TaxCode = null);
public sealed record TaxRequest(Guid RequestId, Guid OrderId, Guid CustomerId, DateOnly Date, string Currency,
    TaxAddress ShipTo, TaxAddress? BillTo, IReadOnlyList<TaxLine> Lines, TaxAddress? Origin = null);
public sealed record TaxComponent(string LineReference, string Jurisdiction, string TaxType, decimal TaxableAmount, decimal Rate, decimal Amount);
public sealed record TaxResult(string Provider, string ProviderVersion, string ProviderCalculationId, bool Simulated,
    IReadOnlyList<TaxComponent> Components, string EvidenceJson);

/// <summary>Quote/calculation only, not commit/remit/refund. Adapters must preserve RequestId as provider correlation/idempotency.
/// Network calls happen outside database transactions. Never interpret provider failure as zero tax.</summary>
public interface ITaxProvider
{
    Task<TaxResult> Calculate(TaxRequest request, CancellationToken ct = default);
}

public sealed class TaxProviderException(string message, Exception inner) : Exception(message, inner);

public sealed record StubTaxRate(string Jurisdiction, string TaxType, [property: System.Text.Json.Serialization.JsonRequired] decimal Rate);
public sealed class StubTaxProvider(IReadOnlyList<StubTaxRate> rates, bool shippingTaxable = true,
    IReadOnlyList<StubTaxExemption>? exemptions = null) : ITaxProvider
{
    public static StubTaxProvider FromJson(string? json, bool shippingTaxable = true, string? exemptionsJson = null) =>
        new(StubTaxOptions.Parse<StubTaxRate>(json), shippingTaxable, StubTaxOptions.Parse<StubTaxExemption>(exemptionsJson));

    public Task<TaxResult> Calculate(TaxRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        StubTaxOptions.ValidateRates(rates);
        StubTaxOptions.ValidateExemptions(exemptions ?? []);
        var exemption = exemptions?.SingleOrDefault(e => e.CustomerId == request.CustomerId);
        var effective = rates.Count == 0 ? new[] { new StubTaxRate("SIMULATED-NO-RATES", "stub", 0) } : rates;
        var components = request.Lines.SelectMany(line => effective.Select(rate =>
        {
            var taxable = exemption is not null || (line.IsShipping && !shippingTaxable) ? 0 : line.Amount;
            return new TaxComponent(line.Reference, rate.Jurisdiction, rate.TaxType, taxable, rate.Rate,
                decimal.Round(taxable * rate.Rate, 2, MidpointRounding.AwayFromZero));
        })).ToArray();
        return Task.FromResult(new TaxResult("stub", exemption is null ? "1" : "2", request.RequestId.ToString(), true, components,
            JsonSerializer.Serialize(new { Warning = "Simulated rates only; not tax advice or jurisdiction determination.", Rates = effective, shippingTaxable, Exemption = exemption })));
    }
}
