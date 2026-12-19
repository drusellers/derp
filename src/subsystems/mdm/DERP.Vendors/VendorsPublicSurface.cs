using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class VendorsPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.list", "List",
            "List through DERP.Vendors.VendorMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Vendors.VendorMasterOperations.List),
            [typeof(global::DERP.Vendors.VendorListQuery), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.count-for-list", "Count matching vendors",
            "Return a filtered vendor count only when aggregate-count authorization permits it.", ModuleOperationKind.Query, nameof(global::DERP.Vendors.VendorMasterOperations.CountForList),
            [typeof(global::System.String), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)], ["mdm.vendors.permissions.read-vendor"]),
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.get", "Get",
            "Get through DERP.Vendors.VendorMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Vendors.VendorMasterOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.get-by-number", "Get By Number",
            "Get By Number through DERP.Vendors.VendorMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Vendors.VendorMasterOperations.GetByNumber),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.create", "Create",
            "Create through DERP.Vendors.VendorMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Vendors.VendorMasterOperations.Create),
            [typeof(global::DERP.Vendors.CreateVendor), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Vendors.VendorMasterOperations), "mdm.vendors.vendor-master-operations.update", "Update",
            "Update through DERP.Vendors.VendorMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Vendors.VendorMasterOperations.Update),
            [typeof(global::DERP.Vendors.UpdateVendor), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("mdm.vendors.permissions.maintain-vendor", "Resource authorization operation MaintainVendor; evaluated by the owning service.", "MaintainVendor"),
        new("mdm.vendors.permissions.read-vendor", "Resource authorization operation ReadVendor; evaluated by the owning service.", "ReadVendor"),
    ]);
}
