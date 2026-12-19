using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class InventoryPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.list", "List",
            "List through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Inventory.ItemMasterOperations.List),
            [typeof(global::DERP.Inventory.ItemListQuery), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.count-for-list", "Count matching items",
            "Return a filtered item count only when aggregate-count authorization permits it.", ModuleOperationKind.Query, nameof(global::DERP.Inventory.ItemMasterOperations.CountForList),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)], ["ims.inventory.permissions.read-item"]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.get", "Get",
            "Get through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Inventory.ItemMasterOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.get-by-number", "Get By Number",
            "Get By Number through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Inventory.ItemMasterOperations.GetByNumber),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.create", "Create",
            "Create through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Inventory.ItemMasterOperations.Create),
            [typeof(global::DERP.Inventory.CreateItem), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.update", "Update",
            "Update through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Inventory.ItemMasterOperations.Update),
            [typeof(global::DERP.Inventory.UpdateItem), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.save-measurements", "Save Measurements",
            "Save Measurements through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Inventory.ItemMasterOperations.SaveMeasurements),
            [typeof(global::DERP.Inventory.SaveItemMeasurements), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Inventory.ItemMasterOperations), "ims.inventory.item-master-operations.remove-measurements", "Remove Measurements",
            "Remove Measurements through DERP.Inventory.ItemMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Inventory.ItemMasterOperations.RemoveMeasurements),
            [typeof(global::DERP.Inventory.RemoveItemMeasurements), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("ims.inventory.permissions.maintain-item", "Resource authorization operation MaintainItem; evaluated by the owning service.", "MaintainItem"),
        new("ims.inventory.permissions.read-item", "Resource authorization operation ReadItem; evaluated by the owning service.", "ReadItem"),
    ]);
}
