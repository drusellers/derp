using DERP.Abstractions.Modules;
using DERP.Tax;

namespace DERP.ModuleDeclarations;

internal static class TaxSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new(StubTaxOptions.RatesKey, "Simulated tax rates", "JSON array of StubTaxRate",
            "Additive destination rate components; each row contains jurisdiction, taxType, fractional rate and optional countryCode/region.",
            ModuleSettingKind.Configuration, "Global / environment", "[] (simulated zero tax)",
            "Rates 0–1 with at most eight decimals; unique jurisdiction/type/destination. Destination codes must be paired uppercase two-letter codes. Not legal-rate lookup.",
            "Settings → Tax → Rate components"),
        new(StubTaxOptions.ShippingKey, "Tax shipping", "boolean",
            "Include shipping charges in the simulated taxable amount.",
            ModuleSettingKind.Configuration, "Global / environment", "true",
            "true or false. Changes affect subsequent explicit calculations, not historical documents.",
            "Settings → Tax → Rate components"),
        new(StubTaxOptions.ExemptionsKey, "Customer exemptions", "JSON array of StubTaxExemption",
            "Explicit simulation exemptions containing customerId and reason; no certificate verification is performed.",
            ModuleSettingKind.Configuration, "Global / environment", "[]",
            "Each existing customer UUID at most once; single-line reason of 1–500 characters. Removing a row revokes it on save.",
            "Settings → Tax → Customer exemptions")
    ];
}
