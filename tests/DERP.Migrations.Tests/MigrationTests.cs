using DERP.Customers;
using DERP.Inventory;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Migrations.Tests;

public sealed class MigrationModelTests
{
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
                    Assert.That(context.Database.GetMigrations().Count(), Is.EqualTo(1), context.GetType().Name);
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
                    Assert.That((await context.Database.GetAppliedMigrationsAsync()).Count(), Is.EqualTo(1), context.GetType().Name);
                    Assert.That(await context.Database.GetPendingMigrationsAsync(), Is.Empty, context.GetType().Name);
                }
            }

            await using var inspect = new NpgsqlConnection(settings.ConnectionString);
            await inspect.OpenAsync();
            await using var tables = new NpgsqlCommand("""
                SELECT table_schema || '.' || table_name
                FROM information_schema.tables
                WHERE table_type = 'BASE TABLE'
                  AND table_schema IN ('configuration', 'IAM', 'customers', 'inventory', 'gl', 'sales')
                ORDER BY 1
                """, inspect);
            var actualTables = new List<string>();
            await using (var reader = await tables.ExecuteReaderAsync())
                while (await reader.ReadAsync())
                    actualTables.Add(reader.GetString(0));
            Assert.That(actualTables, Is.EquivalentTo(new[]
            {
                "configuration.configuration_entries", "configuration.__EFMigrationsHistory",
                "IAM.users", "IAM.identities", "IAM.__EFMigrationsHistory",
                "customers.customers", "customers.__EFMigrationsHistory",
                "inventory.items", "inventory.__EFMigrationsHistory",
                "gl.accounts", "gl.journal_entries", "gl.postings", "gl.__EFMigrationsHistory",
                "sales.sales_orders", "sales.sales_order_lines", "sales.__EFMigrationsHistory",
            }));

            var customers = contexts.OfType<CustomersDbContext>().Single();
            var customer = new Customer("Migration customer");
            customers.Add(customer);
            await customers.SaveChangesAsync();
            var inventory = contexts.OfType<InventoryDbContext>().Single();
            var item = new Item("Migration item", 12.3456m);
            inventory.Add(item);
            await inventory.SaveChangesAsync();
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
