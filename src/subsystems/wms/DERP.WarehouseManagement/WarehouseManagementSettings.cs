using DERP.Abstractions.Modules;
using DERP.Warehouse;

namespace DERP.ModuleDeclarations;

internal static class WarehouseManagementSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("WarehouseFacility." + nameof(WarehouseFacility.RequirePicking), "Require picking", "boolean",
            "Require picking execution before outbound shipment confirmation. Shipment plans may add a requirement but cannot bypass warehouse policy.",
            ModuleSettingKind.Record, "Per warehouse", "false",
            "Independent of packing. Policy changes use warehouse UUID and expected version; confirmation checks current policy.",
            "Warehouse execution policy"),
        new("WarehouseFacility." + nameof(WarehouseFacility.RequirePacking), "Require packing", "boolean",
            "Require packing execution before outbound shipment confirmation.",
            ModuleSettingKind.Record, "Per warehouse", "false",
            "Independent of picking. No environment override; policy changes use warehouse UUID and expected version.",
            "Warehouse execution policy")
    ];
}
