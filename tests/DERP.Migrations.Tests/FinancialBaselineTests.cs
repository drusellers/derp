using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DERP.Migrations.Tests;

[NonParallelizable]
public sealed class FinancialBaselineTests
{
    private string connectionString = null!;

    [SetUp]
    public async Task Setup()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_financial_guard_" + Guid.NewGuid().ToString("N") };
        connectionString = settings.ConnectionString;
        await using var db = new SystemDbContext(ModuleContexts.Options<SystemDbContext>("system", connectionString));
        await db.GetService<IRelationalDatabaseCreator>().CreateAsync();
    }

    [TearDown]
    public async Task Cleanup()
    {
        await using var db = new SystemDbContext(ModuleContexts.Options<SystemDbContext>("system", connectionString));
        await db.Database.EnsureDeletedAsync();
    }

    private async Task Execute(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    [Test]
    public async Task Missing_or_empty_financial_schemas_are_accepted_without_seeding()
    {
        await Execute(FinancialBaselineGuard.Sql);
        await Execute("CREATE SCHEMA gl; CREATE TABLE gl.accounts (id uuid PRIMARY KEY)");
        await Execute(FinancialBaselineGuard.Sql);
        await Execute(FinancialBaselineGuard.Sql);
    }

    [TestCase("gl", "accounts")]
    [TestCase("gl", "journal_entries")]
    [TestCase("gl", "accounting_periods")]
    [TestCase("receivables", "invoices")]
    [TestCase("receivables", "financial_settings")]
    [TestCase("payables", "payments")]
    [TestCase("payables", "financial_settings")]
    [TestCase("purchasing", "purchase_receipts")]
    public async Task Legacy_rows_are_rejected_without_modification(string schema, string table)
    {
        await Execute($"CREATE SCHEMA {schema}; CREATE TABLE {schema}.{table} (id uuid PRIMARY KEY); INSERT INTO {schema}.{table} VALUES (gen_random_uuid())");
        var error = Assert.ThrowsAsync<PostgresException>(() => Execute(FinancialBaselineGuard.Sql));
        Assert.Multiple(() =>
        {
            Assert.That(error!.SqlState, Is.EqualTo("55000"));
            Assert.That(error.MessageText, Does.Contain($"{schema}.{table}"));
            Assert.That(error.Hint, Does.Contain("No automatic conversion or reset"));
        });
        // Preflight is read-only: the original evidence survives the failed deployment.
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand($"SELECT count(*) FROM {schema}.{table}", connection);
        Assert.That(await count.ExecuteScalarAsync(), Is.EqualTo(1L));
    }

    [Test]
    public async Task Deployed_ownership_constraints_reject_cross_chart_postings_and_definition_mutation()
    {
        var contexts = ModuleContexts.CreateAll(connectionString);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            await using var source = NpgsqlDataSource.Create(connectionString);
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
            var gl = contexts.OfType<DERP.GL.GlDbContext>().Single();
            var account = new DERP.GL.Account("1000", "Cash", DERP.GL.AccountType.Asset);
            gl.Add(account); await gl.SaveChangesAsync();
            var journal = new DERP.GL.JournalEntry(new(2026, 1, 1), "Ownership draft");
            journal.AddPosting(account.Id, 1, 0); gl.Add(journal); await gl.SaveChangesAsync();
            await Execute("""
                INSERT INTO gl.charts_of_accounts (id, legal_entity_id, name, created_at, created_by, version)
                SELECT 'f0700000-0000-0000-0000-000000000001', legal_entity_id, 'Other chart', CURRENT_TIMESTAMP, 'test', gen_random_uuid()
                    FROM gl.charts_of_accounts LIMIT 1;
                INSERT INTO gl.accounts (id, chart_of_accounts_id, number, name, type, is_active, created_at, created_by, version)
                VALUES ('f0700000-0000-0000-0000-000000000002', 'f0700000-0000-0000-0000-000000000001', 'OTHER', 'Other chart account', 'Asset', true, CURRENT_TIMESTAMP, 'test', gen_random_uuid());
                """);
            var wrongOwner = Assert.ThrowsAsync<PostgresException>(() => Execute($"""
                INSERT INTO gl.postings (id, journal_entry_id, account_id, chart_of_accounts_id, line_number, debit, credit, created_at, created_by, version)
                VALUES (gen_random_uuid(), '{journal.Id}', 'f0700000-0000-0000-0000-000000000002', '{journal.ChartOfAccountsId}', 2, 0, 1, CURRENT_TIMESTAMP, 'test', gen_random_uuid());
                """));
            Assert.That(wrongOwner!.SqlState, Is.EqualTo("23503"));
            foreach (var sql in new[] { "UPDATE gl.accounts SET chart_of_accounts_id = gen_random_uuid()", "UPDATE gl.ledgers SET functional_currency = 'EUR'", "DELETE FROM gl.financial_books_operations", "TRUNCATE gl.financial_books_operations" })
                Assert.That(Assert.ThrowsAsync<PostgresException>(() => Execute(sql))!.SqlState, Is.EqualTo("P0001"), sql);
            await Execute(FinancialBaselineGuard.Sql);
            Assert.That(Assert.ThrowsAsync<PostgresException>(() => Execute("INSERT INTO onboarding.local_company_binding (id, company_id) VALUES (1, gen_random_uuid())"))!.SqlState, Is.EqualTo("55000"));
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
            Assert.That(root, Is.Not.Null);
            var starter = await File.ReadAllTextAsync(Path.Combine(root!.FullName, "scripts", "initialize-company.sql"));
            await Execute(starter);
            await Execute(starter); // Existing binding is retained on explicit starter replay.
        }
        finally { foreach (var context in contexts) await context.DisposeAsync(); }
    }

    [Test]
    public async Task Company_binding_checks_force_a_stale_serializable_snapshot_to_retry()
    {
        var contexts = ModuleContexts.CreateAll(connectionString);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            await using var source = NpgsqlDataSource.Create(connectionString);
            await using var connection = await source.OpenConnectionAsync();
            await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await using (var snapshot = new NpgsqlCommand("SELECT revision FROM gl.financial_identity_fence", connection, transaction))
                Assert.That(await snapshot.ExecuteScalarAsync(), Is.EqualTo(0L));
            // Books commit after the other command has already taken its serializable snapshot.
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(source);
            var company = await contexts.OfType<DERP.GL.GlDbContext>().Single().LegalEntities.Select(e => e.Id).SingleAsync();
            await using var insert = new NpgsqlCommand("INSERT INTO onboarding.local_company_binding (id, company_id) VALUES (1, @company)", connection, transaction);
            insert.Parameters.AddWithValue("company", company);
            var failure = Assert.ThrowsAsync<PostgresException>(async () => await insert.ExecuteNonQueryAsync());
            Assert.That(failure!.SqlState, Is.EqualTo("40001"), "Advisory locking alone would retain the stale snapshot.");
            await transaction.RollbackAsync();
            await Execute($"INSERT INTO onboarding.local_company_binding (id, company_id) VALUES (1, '{company}')");
        }
        finally { foreach (var context in contexts) await context.DisposeAsync(); }
    }

    [Test]
    public async Task Recorded_foundation_allows_repeated_deployment_of_populated_books()
    {
        await Execute("CREATE SCHEMA gl; CREATE TABLE gl.\"__EFMigrationsHistory\" (\"MigrationId\" text PRIMARY KEY); CREATE TABLE gl.accounts (id uuid PRIMARY KEY); INSERT INTO gl.accounts VALUES (gen_random_uuid())");
        // An unrelated migration receipt must not bypass the baseline guard.
        await Execute("INSERT INTO gl.\"__EFMigrationsHistory\" VALUES ('other')");
        Assert.ThrowsAsync<PostgresException>(() => Execute(FinancialBaselineGuard.Sql));
        await Execute($"INSERT INTO gl.\"__EFMigrationsHistory\" VALUES ('{FinancialBaselineGuard.MigrationId}')");
        await Execute(FinancialBaselineGuard.Sql);
    }
}
