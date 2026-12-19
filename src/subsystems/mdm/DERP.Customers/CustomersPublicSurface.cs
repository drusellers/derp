using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class CustomersPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerAddressOperations), "mdm.customers.customer-address-operations.list", "List",
            "List through DERP.Customers.CustomerAddressOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerAddressOperations.List),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerAddressOperations), "mdm.customers.customer-address-operations.save", "Save",
            "Save through DERP.Customers.CustomerAddressOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Customers.CustomerAddressOperations.Save),
            [typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::DERP.Customers.SaveCustomerAddress), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerAddressOperations), "mdm.customers.customer-address-operations.create-pair", "Create Pair",
            "Create Pair through DERP.Customers.CustomerAddressOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Customers.CustomerAddressOperations.CreatePair),
            [typeof(global::System.Guid), typeof(global::DERP.Customers.SaveCustomerAddress), typeof(global::DERP.Customers.SaveCustomerAddress), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.list", "List",
            "List through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerMasterOperations.List),
            [typeof(global::DERP.Customers.CustomerListQuery), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.count-for-list", "Count matching customers",
            "Return a filtered customer count only when aggregate-count authorization permits it.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerMasterOperations.CountForList),
            [typeof(global::System.String), typeof(global::System.Boolean), typeof(global::System.Threading.CancellationToken)], ["mdm.customers.permissions.read-customer"]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.search", "Search",
            "Search through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerMasterOperations.Search),
            [typeof(global::DERP.Customers.CustomerSearchQuery), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.get", "Get",
            "Get through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerMasterOperations.Get),
            [typeof(global::System.Guid), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.get-by-number", "Get By Number",
            "Get By Number through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.Customers.CustomerMasterOperations.GetByNumber),
            [typeof(global::System.String), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.create", "Create",
            "Create through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Customers.CustomerMasterOperations.Create),
            [typeof(global::DERP.Customers.CreateCustomer), typeof(global::System.Threading.CancellationToken)]),
        ModuleOperation.ForMethod(typeof(global::DERP.Customers.CustomerMasterOperations), "mdm.customers.customer-master-operations.update", "Update",
            "Update through DERP.Customers.CustomerMasterOperations. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.Customers.CustomerMasterOperations.Update),
            [typeof(global::DERP.Customers.UpdateCustomer), typeof(global::System.Threading.CancellationToken)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [
        new("mdm.customers.permissions.maintain-customer", "Resource authorization operation MaintainCustomer; evaluated by the owning service.", "MaintainCustomer"),
        new("mdm.customers.permissions.manage-customer-addresses", "Resource authorization operation ManageCustomerAddresses; evaluated by the owning service.", "ManageCustomerAddresses"),
        new("mdm.customers.permissions.read-customer", "Resource authorization operation ReadCustomer; evaluated by the owning service.", "ReadCustomer"),
        new("mdm.customers.permissions.read-customer-addresses", "Resource authorization operation ReadCustomerAddresses; evaluated by the owning service.", "ReadCustomerAddresses"),
    ]);
}
