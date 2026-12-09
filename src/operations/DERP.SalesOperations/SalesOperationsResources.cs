using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class SalesOperationsResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("sales.posting-settings", "DERP.SalesOperations", "Sales posting settings", DataClass.Configuration, "AR, revenue, cash, tax-payable and freight-revenue account mappings", "Configuration key and environment scope", ["gl.accounts"], Scoped),
        R("sales.tax-settings", "DERP.SalesOperations / DERP.Tax", "Sales tax settings", DataClass.Configuration, "Provider selection, destination rates, shipping taxation and customer exemptions", "Typed setting keys and scope", ["customers.customers"], Scoped + " Only installed providers are usable; edits never recalculate existing documents."),
        R("sales.freight-settings", "DERP.SalesOperations", "Freight settings", DataClass.Configuration, "Demo carrier/service offerings, charges and delivery defaults", "Carrier/service IDs; scoped settings", ["warehouse.warehouses"], Scoped + " Simulated provider only; external carrier integrations are not implied."),
        R("sales.ship-via", "DERP.SalesOperations", "Ship Via policies", DataClass.Configuration, "Delivery intent and eligible carrier/service routing policy", "Policy ID; scoped settings", ["sales.freight-settings"], Scoped),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
