using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class CustomersResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("customers.customers", "DERP.Customers", "Customers", Master, "Shared customer identities", "UUID; editable unique customer number", [], "Deactivate; retain document history."),
        R("customers.addresses", "DERP.Customers", "Customer addresses", Master, "Customer-owned ship-to and bill-to postal data", "UUID scoped to customer", ["customers.customers"], "Audited/versioned; documents snapshot addresses; deactivate rather than delete.", "customers.customers"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
