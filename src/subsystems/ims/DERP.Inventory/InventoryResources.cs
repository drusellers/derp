using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class InventoryResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("inventory.items", "DERP.Inventory", "Items", Master, "Shared item identities and standard prices", "UUID; editable unique item number", [], "Stocking unit is immutable; standard price is not inventory cost."),
        R("inventory.measurements", "DERP.Inventory", "Item measurement profiles", Master, "Packaged measurements for a represented stocking quantity", "Owned item/profile UUID", ["inventory.items"], "No quantity-unit conversions; the setup loader does not maintain these profiles.", "inventory.items"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
