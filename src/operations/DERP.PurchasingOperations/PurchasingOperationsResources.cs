using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class PurchasingOperationsResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("purchasing.posting-settings", "DERP.PurchasingOperations", "Purchase posting settings", DataClass.Configuration, "Inventory, accrual, AP and cash account mappings", "Configuration key and environment scope", ["gl.accounts"], Scoped),
        R("purchasing.invoice-charge-settings", "DERP.PurchasingOperations", "Purchase invoice charge settings", DataClass.Configuration, "Freight/tax expense posting mappings and supported charge policy", "Typed scoped keys", ["gl.accounts"], Scoped + " Not landed cost or recoverable tax."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
