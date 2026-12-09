using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class DataLoaderPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.DataLoader.DataDirectoryReader), "data-loader.data-directory-reader.read", "Read",
            "Read through DERP.DataLoader.DataDirectoryReader. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.DataLoader.DataDirectoryReader.ReadAsync),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.DataLoader.DataLoader), "data-loader.data-loader.preview", "Preview",
            "Preview through DERP.DataLoader.DataLoader. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.DataLoader.DataLoader.PreviewAsync),
            [typeof(global::System.String), typeof(global::DERP.DataLoader.LoadOptions), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.DataLoader.DataLoader), "data-loader.data-loader.load", "Load",
            "Load through DERP.DataLoader.DataLoader. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.DataLoader.DataLoader.LoadAsync),
            [typeof(global::System.String), typeof(global::DERP.DataLoader.LoadOptions), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("data-loader.permissions.read-ledger", "Read the ledger prerequisite before loading financial setup.", "ReadLedger"),
        new("data-loader.permissions.maintain-warehouse", "Resource authorization operation MaintainWarehouse; evaluated by the owning service.", "MaintainWarehouse"),
        new("data-loader.permissions.set-customer-financial-settings", "Resource authorization operation SetCustomerFinancialSettings; evaluated by the owning service.", "SetCustomerFinancialSettings"),
        new("data-loader.permissions.set-vendor-financial-settings", "Resource authorization operation SetVendorFinancialSettings; evaluated by the owning service.", "SetVendorFinancialSettings"),
    ]);
}
