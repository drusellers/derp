using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class StockResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("stock.movements", "DERP.Stock", "Stock movements", Transaction, "Immutable receipts, issues, adjustments and balanced transfers", "Movement UUID is command identity", ["inventory.items", "warehouse.bins"], "No update/delete; all supported withdrawals protect allocation grants; no valuation."),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
