using DERP.GL;
using DERP.EventManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Migrations.Tests;

[NonParallelizable]
public sealed class GovernedJournalMigrationTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Existing_books_keep_posted_history_or_fail_closed_without_inventing_corrections(bool balanced)
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_journal_upgrade_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var context in contexts)
            {
                if (context is GlDbContext)
                    await context.GetService<IMigrator>().MigrateAsync(context.Database.GetMigrations().TakeWhile(m => !m.EndsWith("_GovernedJournals", StringComparison.Ordinal)).Last());
                else await context.Database.MigrateAsync();
            }
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(settings.ConnectionString);
            var gl = contexts.OfType<GlDbContext>().Single(); var ledger = await gl.Ledgers.AsNoTracking().SingleAsync();
            // Seed the historical Open-only schema explicitly; current CreateYear intentionally creates Future periods.
            var yearId = Guid.NewGuid();
            await gl.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO gl.fiscal_years (id, fiscal_calendar_id, year, created_at, created_by, version)
                    VALUES ({yearId}, {ledger.FiscalCalendarId}, 2026, now(), 'legacy', gen_random_uuid());
                INSERT INTO gl.fiscal_periods (id, fiscal_year_id, fiscal_calendar_id, year, month, start_date, end_date, created_at, created_by, version)
                    SELECT gen_random_uuid(), {yearId}, {ledger.FiscalCalendarId}, 2026, m, make_date(2026,m,1),
                        (make_date(2026,m,1) + interval '1 month - 1 day')::date, now(), 'legacy', gen_random_uuid() FROM generate_series(1,12) m;
                INSERT INTO gl.accounting_periods (id, ledger_id, fiscal_calendar_id, fiscal_period_id, year, month, start_date, end_date, status, created_at, created_by, version)
                    SELECT gen_random_uuid(), {ledger.Id}, fiscal_calendar_id, id, year, month, start_date, end_date, CASE WHEN month = 1 THEN 'Closed' ELSE 'Open' END, now(), 'legacy', gen_random_uuid()
                    FROM gl.fiscal_periods WHERE fiscal_year_id = {yearId};
                """);
            var id = Guid.NewGuid(); var cash = Guid.NewGuid(); var equity = Guid.NewGuid(); var version = Guid.NewGuid();
            var recorded = new DateTimeOffset(2026, 1, 20, 12, 0, 0, TimeSpan.Zero);
            await gl.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO gl.accounts (id, chart_of_accounts_id, number, name, type, is_active, created_at, created_by, version)
                VALUES ({cash}, {ledger.ChartOfAccountsId}, '1000', 'Cash', 'Asset', true, {recorded}, 'legacy', gen_random_uuid()),
                    ({equity}, {ledger.ChartOfAccountsId}, '3000', 'Equity', 'Equity', true, {recorded}, 'legacy', gen_random_uuid());
                INSERT INTO gl.journal_entries (id, ledger_id, chart_of_accounts_id, accounting_date, description, source_module, source_document_id,
                    status, posted_at, posted_by, created_at, created_by, version)
                VALUES ({id}, {ledger.Id}, {ledger.ChartOfAccountsId}, DATE '2026-01-15', 'Retained original', 'receivables', 'legacy-document',
                    'Posted', {recorded}, 'legacy', {recorded}, 'legacy', {version});
                INSERT INTO gl.postings (id, journal_entry_id, chart_of_accounts_id, line_number, account_id, debit, credit, created_at, created_by, version)
                VALUES (gen_random_uuid(), {id}, {ledger.ChartOfAccountsId}, 1, {cash}, 100, 0, {recorded}, 'legacy', gen_random_uuid()),
                    (gen_random_uuid(), {id}, {ledger.ChartOfAccountsId}, 2, {equity}, 0, {balanced switch { true => 100m, false => 99m }}, {recorded}, 'legacy', gen_random_uuid());
                """);
            if (!balanced)
            {
                var error = Assert.ThrowsAsync<PostgresException>(async () => await gl.Database.MigrateAsync());
                Assert.That(error!.MessageText, Does.Contain("not balanced"));
                await using var c = new NpgsqlConnection(settings.ConnectionString); await c.OpenAsync();
                await using var columns = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'gl' AND table_name = 'journal_entries' AND column_name = 'occurrence_date')", c);
                Assert.That(await columns.ExecuteScalarAsync(), Is.False, "A rejected migration rolls back its metadata additions.");
                await using var difference = new NpgsqlCommand("SELECT sum(debit - credit) FROM gl.postings", c);
                Assert.That(await difference.ExecuteScalarAsync(), Is.EqualTo(1m), "Never silently correct legacy financial amounts.");
                return;
            }
            await gl.Database.MigrateAsync(); await gl.Database.MigrateAsync();
            var journal = await gl.JournalEntries.AsNoTracking().Include(j => j.Postings).SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(journal.Id, Is.EqualTo(id)); Assert.That(journal.Version, Is.EqualTo(version));
                Assert.That(journal.Status, Is.EqualTo(JournalEntryStatus.Posted)); Assert.That(journal.Postings.Count, Is.EqualTo(2));
                Assert.That(journal.SourceDocumentId, Is.EqualTo("legacy-document")); Assert.That(journal.SourceEffect, Is.EqualTo("original"));
                Assert.That(journal.OccurrenceDate, Is.EqualTo(journal.AccountingDate), "Explicit legacy accounting-date fallback, not invented invoice history.");
                Assert.That(journal.RecordedAt, Is.EqualTo(recorded)); Assert.That(journal.ValidatedAt, Is.EqualTo(journal.PostedAt));
            });
            Assert.That(journal.PostingIntent, Is.EqualTo(JournalPostingIntent.Standard));
            var periods = await gl.AccountingPeriods.AsNoTracking().OrderBy(p => p.Month).ToListAsync();
            Assert.That(periods[0].Status, Is.EqualTo(AccountingPeriodStatus.Closed), "Upgrade preserves closed historical months.");
            Assert.That(periods.Skip(1).Select(p => p.Status), Is.All.EqualTo(AccountingPeriodStatus.Open), "Upgrade never silently locks existing open months.");
            Assert.That(await gl.JournalOperations.CountAsync(), Is.Zero);
            Assert.That(await contexts.OfType<EventDbContext>().Single().Events.CountAsync(), Is.Zero, "Do not back-publish historical financial facts.");
        }
        finally
        {
            foreach (var context in contexts) await context.DisposeAsync();
            await using var cleanup = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
