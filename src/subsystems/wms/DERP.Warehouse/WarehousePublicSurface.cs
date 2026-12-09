using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class WarehousePublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseMasterOperations), "wms.warehouse.warehouse-master-operations.list", "List",
            "List through DERP.Warehouse.WarehouseMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Warehouse.WarehouseMasterOperations.List),
            [typeof(global::DERP.Warehouse.WarehouseListQuery), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseMasterOperations), "wms.warehouse.warehouse-master-operations.get", "Get",
            "Get through DERP.Warehouse.WarehouseMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Warehouse.WarehouseMasterOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseMasterOperations), "wms.warehouse.warehouse-master-operations.get-by-code", "Get By Code",
            "Get By Code through DERP.Warehouse.WarehouseMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Warehouse.WarehouseMasterOperations.GetByCode),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseMasterOperations), "wms.warehouse.warehouse-master-operations.create", "Create",
            "Create through DERP.Warehouse.WarehouseMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Warehouse.WarehouseMasterOperations.Create),
            [typeof(global::DERP.Warehouse.CreateWarehouse), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseMasterOperations), "wms.warehouse.warehouse-master-operations.update", "Update",
            "Update through DERP.Warehouse.WarehouseMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Warehouse.WarehouseMasterOperations.Update),
            [typeof(global::DERP.Warehouse.UpdateWarehouse), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseOperations), "wms.warehouse.warehouse-operations.add-bin", "Add Bin",
            "Add Bin through DERP.Warehouse.WarehouseOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Warehouse.WarehouseOperations.AddBin),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseOperations), "wms.warehouse.warehouse-operations.change-default-bin", "Change Default Bin",
            "Change Default Bin through DERP.Warehouse.WarehouseOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Warehouse.WarehouseOperations.ChangeDefaultBin),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Warehouse.WarehouseOperations), "wms.warehouse.warehouse-operations.edit-bin", "Edit Bin",
            "Edit Bin through DERP.Warehouse.WarehouseOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Warehouse.WarehouseOperations.EditBin),
            [typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.Guid), typeof(global::System.String), typeof(global::System.String), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("wms.warehouse.permissions.maintain-warehouse", "Resource authorization operation MaintainWarehouse; evaluated by the owning service.", "MaintainWarehouse"),
        new("wms.warehouse.permissions.read-warehouse", "Resource authorization operation ReadWarehouse; evaluated by the owning service.", "ReadWarehouse"),
    ]);
}
