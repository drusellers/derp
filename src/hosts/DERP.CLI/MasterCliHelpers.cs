using DERP.Abstractions;
using DERP.Customers;
using DERP.Inventory;
using DERP.Vendors;
using DERP.GL;
using DERP.Warehouse;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private static FieldChange<T> Change<T>(T value) => new(value is not null, value);
    private JournalMaintenance JournalMaintenanceForCli(GlDbContext db, System.CommandLine.ParseResult parse) => new(db,
        new TrustedLocalWorkflowAuthorizer(), new CliActor(parse.GetValue(actor) ?? Environment.GetEnvironmentVariable("DERP_ACTOR")!),
        TimeProvider.System, DERP.ApplicationComposition.EventPublisherComposition.Create(new CliActor(parse.GetValue(actor) ?? Environment.GetEnvironmentVariable("DERP_ACTOR")!)));
    private static CustomerMasterOperations CustomerMasters(CustomersDbContext db) => new(db, new TrustedLocalWorkflowAuthorizer());
    private static VendorMasterOperations VendorMasters(VendorsDbContext db) => new(db, new TrustedLocalWorkflowAuthorizer());
    private static ItemMasterOperations ItemMasters(InventoryDbContext db) => new(db, new TrustedLocalWorkflowAuthorizer());
    private static WarehouseMasterOperations WarehouseMasters(WarehouseDbContext db) => new(db, new TrustedLocalWorkflowAuthorizer());
    private static AccountMasterOperations AccountMasters(GlDbContext db) => new(db, new TrustedLocalWorkflowAuthorizer());
}
