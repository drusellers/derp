using DERP.Customers;
using DERP.Vendors;
using DERP.Payables;
using DERP.Receivables;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Migrations.Tests;

public sealed class CashOrderOriginMigrationTests
{
    [Test]
    public async Task Upgrade_preserves_legacy_cash_as_unlinked_without_funding_or_journals()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection)
            { Database = "postgres" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        var name = "derp_origin_upgrade_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin)) await create.ExecuteNonQueryAsync();
        settings.Database = name;
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var context in contexts)
            {
                if (context is ReceivablesDbContext or PayablesDbContext)
                    await context.GetService<IMigrator>().MigrateAsync(context.Database.GetMigrations()
                        .TakeWhile(m => !m.EndsWith("_CashOrderOrigin", StringComparison.Ordinal)).Last());
                else await context.Database.MigrateAsync();
            }
            var customers = contexts.OfType<CustomersDbContext>().Single();
            var vendors = contexts.OfType<VendorsDbContext>().Single();
            var customer = new Customer("Legacy customer"); customers.Add(customer); await customers.SaveChangesAsync();
            var vendor = new Vendor("Legacy vendor"); vendors.Add(vendor); await vendors.SaveChangesAsync();
            var ar = contexts.OfType<ReceivablesDbContext>().Single();
            var ap = contexts.OfType<PayablesDbContext>().Single();
            var receiptId = Guid.NewGuid(); var paymentId = Guid.NewGuid();
            await ar.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO receivables.receipts (id, customer_id, receipt_date, amount, reference, status, created_at, created_by, version)
                VALUES ({receiptId}, {customer.Id}, DATE '2026-01-15', 10, 'Legacy SO reference', 0, CURRENT_TIMESTAMP, 'upgrade-test', gen_random_uuid())
                """);
            await ap.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO payables.payments (id, vendor_id, payment_date, amount, reference, status, created_at, created_by, version)
                VALUES ({paymentId}, {vendor.Id}, DATE '2026-01-15', 10, 'Legacy PO reference', 0, CURRENT_TIMESTAMP, 'upgrade-test', gen_random_uuid())
                """);
            // This historical regression tests CashOrderOrigin, not the later fresh-baseline ledger cutover.
            await ar.GetService<IMigrator>().MigrateAsync(ar.Database.GetMigrations().Single(m => m.EndsWith("_CashOrderOrigin", StringComparison.Ordinal)));
            await ap.GetService<IMigrator>().MigrateAsync(ap.Database.GetMigrations().Single(m => m.EndsWith("_CashOrderOrigin", StringComparison.Ordinal)));
            Assert.That((await ar.Receipts.SingleAsync()).SourceOrderId, Is.Null);
            Assert.That((await ap.Payments.SingleAsync()).SourceOrderId, Is.Null);
            Assert.That(await ar.OrderFunding.CountAsync(), Is.Zero);
            Assert.That(await ap.OrderFunding.CountAsync(), Is.Zero);
            Assert.That(await contexts.OfType<DERP.GL.GlDbContext>().Single().JournalEntries.CountAsync(), Is.Zero);
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
