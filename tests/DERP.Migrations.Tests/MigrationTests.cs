using DERP.Customers;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Sales;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Migrations.Tests;

public sealed class MigrationModelTests
{
    [Test]
    public void Checked_in_diagnostic_manifest_matches_EF_migration_inventory()
    {
        var contexts = ModuleContexts.CreateAll(ModuleContexts.DesignTimeConnection);
        try
        {
            var checkedIn = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "migration-manifest.json"));
            Assert.That(checkedIn.ReplaceLineEndings("\n"), Is.EqualTo(MigrationManifest.Export(contexts)),
                "Regenerate with the DERP.Migrations manifest command.");
        }
        finally
        {
            foreach (var context in contexts) context.Dispose();
        }
    }

    [Test]
    public void Every_module_has_a_migration_and_an_up_to_date_snapshot()
    {
        var contexts = ModuleContexts.CreateAll(ModuleContexts.DesignTimeConnection);
        try
        {
            foreach (var context in contexts)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(context.Database.GetMigrations(), Is.Not.Empty, context.GetType().Name);
                    Assert.That(context.Database.HasPendingModelChanges(), Is.False, context.GetType().Name);
                });
            }
        }
        finally
        {
            foreach (var context in contexts)
                context.Dispose();
        }
    }
}

[NonParallelizable]
public sealed class MigrationPostgresTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task All_modules_coexist_and_can_be_applied_twice(bool useSqlScripts)
    {
        // Never reset a configured database: only create/drop a uniquely named test database.
        var settings = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection);
        var databaseName = "derp_migrations_test_" + Guid.NewGuid().ToString("N");
        settings.Database = "postgres";
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
            await create.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var context in contexts)
                {
                    if (useSqlScripts)
                    {
                        var sql = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
                        await using var connection = new NpgsqlConnection(settings.ConnectionString);
                        await connection.OpenAsync();
                        await using var command = new NpgsqlCommand(sql, connection);
                        await command.ExecuteNonQueryAsync();
                    }
                    else
                        await context.Database.MigrateAsync();
                    Assert.That(await context.Database.GetAppliedMigrationsAsync(), Is.EquivalentTo(context.Database.GetMigrations()), context.GetType().Name);
                    Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Empty, context.GetType().Name);
                }
            }

            await using var source = NpgsqlDataSource.Create(settings.ConnectionString);
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
            await using var inspect = new NpgsqlConnection(settings.ConnectionString);
            await inspect.OpenAsync();
            await using var tables = new NpgsqlCommand("""
                SELECT table_schema || '.' || table_name
                FROM information_schema.tables
                WHERE table_type = 'BASE TABLE'
                  AND table_schema IN ('scheduling', 'runtime', 'quartz', 'events', 'ui', 'system', 'configuration', 'IAM', 'customers', 'vendors', 'inventory', 'warehouse', 'stock', 'gl', 'sales', 'purchasing', 'receivables', 'payables', 'planning', 'functional_design', 'payment_terms', 'llm', 'onboarding')
                ORDER BY 1
                """, inspect);
            var actualTables = new List<string>();
            await using (var reader = await tables.ExecuteReaderAsync())
                while (await reader.ReadAsync())
                    actualTables.Add(reader.GetString(0));
            Assert.That(actualTables, Is.EquivalentTo(new[]
            {
                "scheduling.__EFMigrationsHistory", "scheduling.job_schedules", "scheduling.job_executions",
                "runtime.__EFMigrationsHistory", "runtime.instances",
                "quartz.qrtz_job_details", "quartz.qrtz_triggers", "quartz.qrtz_simple_triggers", "quartz.qrtz_simprop_triggers",
                "quartz.qrtz_cron_triggers", "quartz.qrtz_blob_triggers", "quartz.qrtz_calendars", "quartz.qrtz_paused_trigger_grps",
                "quartz.qrtz_fired_triggers", "quartz.qrtz_scheduler_state", "quartz.qrtz_locks",
                "planning.__EFMigrationsHistory", "planning.purchase_proposals", "planning.proposal_operations", "planning.proposal_scopes", "planning.proposal_allocations", "planning.stock_change_notices",
                "functional_design.__EFMigrationsHistory", "functional_design.sessions", "functional_design.operations",
                "onboarding.__EFMigrationsHistory", "onboarding.onboarding", "onboarding.onboarding_item", "onboarding.onboarding_entry",
                "onboarding.onboarding_attachment", "onboarding.onboarding_item_dependency", "onboarding.onboarding_operation", "onboarding.local_company_binding",
                "payment_terms.terms", "payment_terms.__EFMigrationsHistory",
                "receivables.financial_settings", "receivables.order_terms", "receivables.order_funding",
                "payables.financial_settings", "payables.order_terms", "payables.order_funding",
                "llm.__EFMigrationsHistory", "llm.catalog_providers", "llm.catalog_models", "llm.catalog_state", "llm.approved_models", "llm.profiles", "llm.profile_entries", "llm.environment_defaults",
                "events.__EFMigrationsHistory", "events.event", "events.entity_reference", "events.subscription",
                "events.delivery", "events.delivery_attempt", "events.operation", "events.registry_state",
                "system.__EFMigrationsHistory",
                "ui.screen_layouts", "ui.widget_placements", "ui.role_layout_overrides", "ui.workspace_navigation", "ui.__EFMigrationsHistory",
                "configuration.configuration_entries", "configuration.__EFMigrationsHistory",
                "IAM.users", "IAM.identities", "IAM.authentication_bootstrap", "IAM.authentication_sessions", "IAM.__EFMigrationsHistory",
                "customers.customers", "customers.ship_tos", "customers.bill_tos", "customers.__EFMigrationsHistory",
                "vendors.vendors", "vendors.__EFMigrationsHistory",
                "inventory.items", "inventory.item_measurement_profiles", "inventory.__EFMigrationsHistory",
                "warehouse.warehouses", "warehouse.bins", "warehouse.__EFMigrationsHistory",
                "warehouse.allocation_grants", "warehouse.allocation_events", "warehouse.allocation_commands",
                "stock.movements", "stock.__EFMigrationsHistory",
                "gl.ledger_account_balances", "gl.journal_balance_effects", "gl.balance_rebuild_receipts",
                "gl.financial_dimensions", "gl.financial_dimension_values", "gl.dimension_sets", "gl.dimension_set_members",
                "gl.accounts", "gl.journal_entries", "gl.journal_operations", "gl.postings", "gl.accounting_periods", "gl.period_operations", "gl.__EFMigrationsHistory",
                "gl.legal_entities", "gl.ledgers", "gl.charts_of_accounts", "gl.fiscal_calendars", "gl.financial_books_operations", "gl.fiscal_years", "gl.fiscal_periods", "gl.financial_identity_fence",
                "sales.sales_order_freight_calculations", "sales.sales_order_tax_calculations", "sales.sales_orders_tax", "sales.sales_orders", "sales.sales_order_lines", "sales.order_operations", "sales.__EFMigrationsHistory",
                "sales.line_schedules", "sales.shipments", "sales.shipment_lines",
                "receivables.invoice_taxes", "receivables.invoices", "receivables.invoice_lines", "receivables.receipts",
                "receivables.receipt_applications", "receivables.__EFMigrationsHistory",
                "purchasing.purchase_orders", "purchasing.purchase_order_lines", "purchasing.__EFMigrationsHistory",
                "purchasing.purchase_receipts", "purchasing.purchase_receipt_lines", "purchasing.purchase_receipt_bins", "purchasing.purchase_operations",
                "purchasing.line_schedules", "purchasing.supplier_items",
                "payables.invoices", "payables.invoice_lines", "payables.expense_invoice_lines", "payables.payments", "payables.payment_applications",
                "payables.operations", "payables.__EFMigrationsHistory",
            }));

            var warehouses = contexts.OfType<WarehouseDbContext>().Single();
            var warehouse = new WarehouseFacility("Main warehouse");
            warehouses.Add(warehouse);
            await warehouses.SaveChangesAsync();
            Assert.That(warehouse.Code, Is.EqualTo("000001"));
            var locationId = warehouse.Id;
            warehouse.ChangeCode(" main ");
            warehouse.Rename("Main stockroom");
            warehouse.Deactivate();
            await warehouses.SaveChangesAsync();
            warehouses.ChangeTracker.Clear();
            var storedWarehouse = await warehouses.Warehouses.SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(storedWarehouse.Id, Is.EqualTo(locationId));
                Assert.That(storedWarehouse.Code, Is.EqualTo("MAIN"));
                Assert.That(storedWarehouse.Name, Is.EqualTo("Main stockroom"));
                Assert.That(storedWarehouse.IsActive, Is.False);
            });

            var vendors = contexts.OfType<VendorsDbContext>().Single();
            var vendor = new Vendor("Migration vendor");
            vendors.Add(vendor);
            await vendors.SaveChangesAsync();
            Assert.That(vendor.Number, Is.EqualTo("000001"));
            var vendorId = vendor.Id;
            vendor.ChangeNumber("SUPPLIER-001");
            vendor.UpdateContact("Buyer contact", "orders@example.com", "555");
            vendor.Deactivate();
            await vendors.SaveChangesAsync();
            vendors.ChangeTracker.Clear();
            var storedVendor = await vendors.Vendors.SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(storedVendor.Id, Is.EqualTo(vendorId));
                Assert.That(storedVendor.Number, Is.EqualTo("SUPPLIER-001"));
                Assert.That(storedVendor.ContactName, Is.EqualTo("Buyer contact"));
                Assert.That(storedVendor.IsActive, Is.False);
            });

            await using (var extensions = new NpgsqlCommand("SELECT count(*) FROM pg_extension WHERE extname IN ('vector', 'pg_search')", inspect))
                Assert.That(await extensions.ExecuteScalarAsync(), Is.EqualTo(2L));
            await using (var index = new NpgsqlCommand("SELECT indexdef FROM pg_indexes WHERE schemaname = 'customers' AND indexname = 'ix_customers_search'", inspect))
                Assert.That(await index.ExecuteScalarAsync(), Does.Contain("USING paradedb"));

            var customers = contexts.OfType<CustomersDbContext>().Single();
            var customer = new Customer("Migration customer");
            customers.Add(customer);
            await customers.SaveChangesAsync();
            var inventory = contexts.OfType<InventoryDbContext>().Single();
            var item = new Item("Migration item", 12.3456m);
            var measurements = item.AddPackagedMeasurements(12m, 120m, 80m, 200m, LengthUnit.Millimeter, 450m, MassUnit.Gram);
            var otherMeasurements = item.AddPackagedMeasurements(1m, 1m, 2m, 3m, LengthUnit.Inch, 1m, MassUnit.Pound);
            inventory.Add(item);
            await inventory.SaveChangesAsync();
            var storedMeasurements = await inventory.MeasurementProfiles.AsNoTracking().SingleAsync(p => p.Id == measurements.Id);
            Assert.That(storedMeasurements.BoundingVolumeIn(VolumeUnit.CubicCentimeter), Is.EqualTo(1920m));
            Assert.Multiple(() =>
            {
                Assert.That(customer.Number, Is.EqualTo("000001"));
                Assert.That(item.Number, Is.EqualTo("000001"));
            });

            var sales = contexts.OfType<SalesDbContext>().Single();
            var order = new SalesOrder(customer.Id, new DateOnly(2026, 10, 20));
            var line = order.AddLine(item.Id, 2.5m, item.StandardPrice);
            var secondLine = order.AddLine(item.Id, 1m, 0m);
            sales.Add(order);
            await sales.SaveChangesAsync();
            Assert.That(order.Number, Is.EqualTo("000001"));

            customer.ChangeNumber("RENAMED-CUSTOMER");
            item.ChangeNumber("RENAMED-ITEM");
            item.ChangeStandardPrice(99m);
            await customers.SaveChangesAsync();
            await inventory.SaveChangesAsync();
            sales.ChangeTracker.Clear();
            var loaded = await sales.SalesOrders.Include(o => o.Lines).SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(loaded.CustomerId, Is.EqualTo(customer.Id));
                Assert.That(loaded.OrderDate, Is.EqualTo(order.OrderDate));
                Assert.That(loaded.Lines, Has.Count.EqualTo(2));
                Assert.That(loaded.Lines.Single(l => l.Id == line.Id).ItemId, Is.EqualTo(item.Id));
                Assert.That(loaded.Lines.Single(l => l.Id == line.Id).UnitPrice, Is.EqualTo(12.3456m));
            });

            async Task Reject(string sql, string sqlState)
            {
                await using var command = new NpgsqlCommand(sql, inspect);
                var exception = Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync());
                Assert.That(exception!.SqlState, Is.EqualTo(sqlState));
            }

            foreach (var assignment in new[] { "height = 0", "width = -1", "length = 'NaN'",
                         "weight = 'NaN'", "quantity = 0", "dimension_unit = 'Kilogram'",
                         "weight_unit = 'Meter'", "presentation = 'Bare'" })
                await Reject($"UPDATE inventory.item_measurement_profiles SET {assignment} WHERE id = '{measurements.Id}'",
                    PostgresErrorCodes.CheckViolation);
            await Reject($"UPDATE inventory.item_measurement_profiles SET quantity = 12 WHERE id = '{otherMeasurements.Id}'",
                PostgresErrorCodes.UniqueViolation);
            await Reject($"UPDATE inventory.item_measurement_profiles SET item_id = '{Guid.NewGuid()}' WHERE id = '{measurements.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);

            await Reject($"UPDATE sales.sales_orders SET customer_id = '{Guid.NewGuid()}' WHERE id = '{order.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"UPDATE sales.sales_order_lines SET item_id = '{Guid.NewGuid()}' WHERE id = '{line.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"UPDATE sales.sales_order_lines SET sales_order_id = '{Guid.NewGuid()}' WHERE id = '{line.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"DELETE FROM customers.customers WHERE id = '{customer.Id}'", PostgresErrorCodes.RestrictViolation);
            await Reject($"DELETE FROM inventory.items WHERE id = '{item.Id}'", PostgresErrorCodes.RestrictViolation);
            foreach (var assignment in new[] { "quantity = 0", "quantity = -1", "quantity = 'NaN'",
                         "unit_price = -1", "unit_price = 'NaN'", "line_number = 0" })
                await Reject($"UPDATE sales.sales_order_lines SET {assignment} WHERE id = '{line.Id}'",
                    PostgresErrorCodes.CheckViolation);
            await Reject($"UPDATE sales.sales_order_lines SET line_number = 1 WHERE id = '{secondLine.Id}'",
                PostgresErrorCodes.UniqueViolation);

            // This slice allows deleting an order; its lines are not independent documents.
            await sales.SalesOrders.ExecuteDeleteAsync();
            Assert.That(await sales.SalesOrderLines.CountAsync(), Is.Zero);

            var purchasing = contexts.OfType<PurchasingDbContext>().Single();
            var purchase = new PurchaseOrder(vendorId, new DateOnly(2026, 10, 20));
            var purchaseLine = purchase.AddLine(item.Id, 3.5m, 7.25m);
            var otherPurchaseLine = purchase.AddLine(item.Id, 1m, 0m);
            purchasing.Add(purchase);
            await purchasing.SaveChangesAsync();
            Assert.That(purchase.Number, Is.EqualTo("000001"));
            var otherPurchase = new PurchaseOrder(vendorId, purchase.OrderDate);
            purchasing.Add(otherPurchase);
            await purchasing.SaveChangesAsync();
            Assert.That(otherPurchase.Number, Is.EqualTo("000002"));

            storedVendor.ChangeNumber("RENAMED-VENDOR");
            item.ChangeNumber("PURCHASING-ITEM");
            item.ChangeStandardPrice(199m); // selling price is not the purchase cost
            await vendors.SaveChangesAsync();
            await inventory.SaveChangesAsync();
            purchasing.ChangeTracker.Clear();
            var loadedPurchase = await purchasing.PurchaseOrders.Include(o => o.Lines)
                .SingleAsync(o => o.Id == purchase.Id);
            Assert.Multiple(() =>
            {
                Assert.That(loadedPurchase.VendorId, Is.EqualTo(vendorId));
                Assert.That(loadedPurchase.OrderDate, Is.EqualTo(purchase.OrderDate));
                Assert.That(loadedPurchase.Lines, Has.Count.EqualTo(2));
                var loadedLine = loadedPurchase.Lines.Single(l => l.Id == purchaseLine.Id);
                Assert.That(loadedLine.ItemId, Is.EqualTo(item.Id));
                Assert.That(loadedLine.Quantity, Is.EqualTo(3.5m));
                Assert.That(loadedLine.UnitCost, Is.EqualTo(7.25m));
            });

            // Upgrade actual pre-price supplier data through both supported deployment paths.
            var purchasingMigrator = purchasing.GetService<IMigrator>();
            await purchasingMigrator.MigrateAsync(purchasing.Database.GetMigrations().Single(m => m.EndsWith("_PurchasingSchedules")));
            var supplierId = Guid.NewGuid();
            var supplierVersion = Guid.NewGuid();
            await purchasing.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO purchasing.supplier_items (id, vendor_id, item_id, lead_time_days, created_at, version)
                VALUES ({supplierId}, {vendorId}, {item.Id}, 7, {DateTimeOffset.UtcNow}, {supplierVersion})
                """);
            for (var pass = 0; pass < 2; pass++)
            {
                if (useSqlScripts)
                    await purchasing.Database.ExecuteSqlRawAsync(purchasingMigrator.GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent));
                else await purchasing.Database.MigrateAsync();
            }
            var migratedSupplier = await purchasing.SupplierItems.AsNoTracking().SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(migratedSupplier.UnitPrice, Is.EqualTo(1.0000m));
                Assert.That(migratedSupplier.VendorItemNumber, Is.EqualTo("DEMO-PURCHASING-ITEM"));
                Assert.That(migratedSupplier.IsPreferred, Is.False);
                Assert.That(migratedSupplier.Version, Is.EqualTo(supplierVersion));
                Assert.That(migratedSupplier.LeadTimeDays, Is.EqualTo(7));
            });
            var historicalLine = await purchasing.PurchaseOrderLines.AsNoTracking().SingleAsync(l => l.Id == purchaseLine.Id);
            Assert.That(historicalLine.UnitCost, Is.EqualTo(7.25m));
            Assert.That(historicalLine.VendorItemNumber, Is.Null);
            foreach (var assignment in new[] { "unit_price = -1", "unit_price = 'NaN'", "vendor_item_number = ''", "vendor_item_number = ' PADDED '" })
                await Reject($"UPDATE purchasing.supplier_items SET {assignment} WHERE id = '{supplierId}'", PostgresErrorCodes.CheckViolation);
            await using (var defaults = new NpgsqlCommand("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'purchasing' AND table_name = 'supplier_items' AND column_name IN ('unit_price', 'vendor_item_number', 'is_preferred') AND column_default IS NOT NULL", inspect))
                Assert.That(await defaults.ExecuteScalarAsync(), Is.EqualTo(0L));

            await Reject($"UPDATE purchasing.purchase_orders SET vendor_id = '{Guid.NewGuid()}' WHERE id = '{purchase.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"UPDATE purchasing.purchase_order_lines SET item_id = '{Guid.NewGuid()}' WHERE id = '{purchaseLine.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"UPDATE purchasing.purchase_order_lines SET purchase_order_id = '{Guid.NewGuid()}' WHERE id = '{purchaseLine.Id}'",
                PostgresErrorCodes.ForeignKeyViolation);
            await Reject($"DELETE FROM vendors.vendors WHERE id = '{vendorId}'", PostgresErrorCodes.RestrictViolation);
            // Sales orders are already gone, so only Purchasing can block item deletion here.
            await Reject($"DELETE FROM inventory.items WHERE id = '{item.Id}'", PostgresErrorCodes.RestrictViolation);
            foreach (var assignment in new[] { "quantity = 0", "quantity = -1", "quantity = 'NaN'",
                         "unit_cost = -1", "unit_cost = 'NaN'", "line_number = 0" })
                await Reject($"UPDATE purchasing.purchase_order_lines SET {assignment} WHERE id = '{purchaseLine.Id}'",
                    PostgresErrorCodes.CheckViolation);
            await Reject($"UPDATE purchasing.purchase_order_lines SET line_number = 1 WHERE id = '{otherPurchaseLine.Id}'",
                PostgresErrorCodes.UniqueViolation);
            await Reject($"UPDATE purchasing.purchase_orders SET order_number = '000001' WHERE id = '{otherPurchase.Id}'",
                PostgresErrorCodes.UniqueViolation);

            await purchasing.PurchaseOrders.ExecuteDeleteAsync();
            Assert.That(await purchasing.PurchaseOrderLines.CountAsync(), Is.Zero);
            Assert.That(await vendors.Vendors.CountAsync(), Is.EqualTo(1));
            Assert.That(await inventory.Items.CountAsync(), Is.EqualTo(1));

            // Roll back only the index migration; business data and shared extensions survive.
            var customerMigrator = customers.GetService<IMigrator>();
            var previous = customers.Database.GetMigrations().First();
            var latest = customers.Database.GetMigrations().Single(m => m.EndsWith("_CustomerSearch"));
            var rollback = customerMigrator.GenerateScript(latest, previous);
            Assert.That(rollback, Does.Not.Contain("DROP EXTENSION"));
            await customers.Database.ExecuteSqlRawAsync(rollback);
            Assert.That(await customers.Customers.CountAsync(), Is.EqualTo(1));
            await using (var extensions = new NpgsqlCommand("SELECT count(*) FROM pg_extension WHERE extname IN ('vector', 'pg_search')", inspect))
                Assert.That(await extensions.ExecuteScalarAsync(), Is.EqualTo(2L));
            await customers.Database.MigrateAsync();
            var search = await customers.Customers.SearchCustomers("migration").Take(20).ToListAsync();
            Assert.That(search.Select(h => h.Id), Is.EqualTo(new[] { customer.Id }));
            Assert.That(search[0].Score, Is.GreaterThan(0));
        }
        finally
        {
            foreach (var context in contexts)
                await context.DisposeAsync();
            // This name is generated above, never taken from user configuration.
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{databaseName}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
