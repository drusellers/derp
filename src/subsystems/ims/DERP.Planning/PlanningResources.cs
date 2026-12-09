using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class PlanningResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("planning.proposals", "DERP.Planning", "Purchase proposals", Transaction, "Persisted buyer proposals, allocations and refresh/conversion evidence", "Proposal and command UUIDs", ["inventory.items", "warehouse.warehouses", "purchasing.orders", "sales.orders"], "Explicit refresh and buyer conversion; not reservations or automatic buying."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
