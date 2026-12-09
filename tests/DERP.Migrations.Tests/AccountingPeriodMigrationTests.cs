using DERP.Abstractions;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Migrations.Tests;

[NonParallelizable]
public sealed class AccountingPeriodMigrationTests
{
    private sealed class Actor : ICurrentActor { public string ActorId => "migration-test"; }
    private sealed class Access : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(true); }

    [Test]
    public async Task Period_migration_seeds_nothing_and_enforces_calendar_and_receipt_constraints()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_period_migration_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            var gl = contexts.OfType<GlDbContext>().Single();
            Assert.That(await gl.AccountingPeriods.CountAsync(), Is.Zero);
            Assert.That(await gl.PeriodOperations.CountAsync(), Is.Zero);
            await using var source = NpgsqlDataSource.Create(settings.ConnectionString);
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
            await new GlPeriodOperations(source, TimeProvider.System, new Actor(), new Access()).CreateYear(Guid.NewGuid(), 2028);
            await using var connection = await source.OpenConnectionAsync();
            foreach (var sql in new[]
            {
                "UPDATE gl.accounting_periods SET month = 13 WHERE month = 1",
                "UPDATE gl.accounting_periods SET start_date = '2028-01-02' WHERE month = 1",
                "UPDATE gl.accounting_periods SET end_date = '2028-02-28' WHERE month = 2",
                "UPDATE gl.accounting_periods SET status = 'Permanent' WHERE month = 1",
                "UPDATE gl.period_operations SET reason = ' '",
                "UPDATE gl.period_operations SET operation = 'ClosePeriod', period_id = (SELECT id FROM gl.accounting_periods LIMIT 1), before = NULL, after = 'Closed', resulting_version = gen_random_uuid()"
            })
            {
                await using var command = new NpgsqlCommand(sql, connection);
                var failure = Assert.ThrowsAsync<PostgresException>(async () => await command.ExecuteNonQueryAsync(), sql);
                Assert.That(failure!.SqlState, Is.EqualTo("P0001"));
            }
            await using var duplicate = new NpgsqlCommand("INSERT INTO gl.accounting_periods (id, ledger_id, fiscal_calendar_id, fiscal_period_id, year, month, start_date, end_date, status, created_at, created_by, modified_at, modified_by, version) SELECT gen_random_uuid(), ledger_id, fiscal_calendar_id, fiscal_period_id, year, month, start_date, end_date, status, created_at, created_by, modified_at, modified_by, version FROM gl.accounting_periods WHERE month = 1", connection);
            Assert.That(Assert.ThrowsAsync<PostgresException>(async () => await duplicate.ExecuteNonQueryAsync())!.SqlState, Is.EqualTo("23505"));
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
            await using var cleanup = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await cleanup.Database.EnsureDeletedAsync(); // Only the unique disposable database generated above.
        }
    }
}
