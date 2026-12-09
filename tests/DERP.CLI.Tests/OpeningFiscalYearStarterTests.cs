using System.Diagnostics;
using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class OpeningFiscalYearStarterTests
{
    [Test]
    public async Task V23_opening_year_uses_real_CLI_shapes_and_preserves_periods_and_history_on_rerun()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_v23_opening_" + Guid.NewGuid().ToString("N") };
        var contexts = ModuleContexts.CreateAll(settings.ConnectionString);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            await DERP.Testing.AccountingPeriodTestSetup.CreateBooks(settings.ConnectionString);
            var today = DateTimeOffset.UtcNow;
            var year = today.Year.ToString();
            await RunStarter();
            var periods = await Cli("gl", "period", "list", "--year", year);
            Assert.That(periods.GetArrayLength(), Is.EqualTo(12));
            var history = await Cli("gl", "period", "history", "--year", year);
            var creation = history.EnumerateArray().Single(h => h.GetProperty("operation").GetString() == "CreateYear");
            var openingMonth = creation.GetProperty("occurredAt").GetDateTimeOffset().UtcDateTime.Month;
            foreach (var period in periods.EnumerateArray())
                Assert.That(period.GetProperty("status").GetString(), Is.EqualTo(
                    period.GetProperty("month").GetInt32() < openingMonth ? "Closed" : "Open"));
            Assert.That(history.GetArrayLength(), Is.EqualTo(openingMonth + 12));
            var gl = contexts.OfType<GlDbContext>().Single();
            Assert.That(await gl.AccountingPeriods.CountAsync(), Is.EqualTo(12));
            Assert.That(await gl.JournalEntries.CountAsync(), Is.Zero);
            Assert.That(await gl.Accounts.CountAsync(), Is.Zero, "Fiscal setup does not create chart masters or opening journals.");
            await RunStarter();
            Assert.That((await Cli("gl", "period", "list", "--year", year)).GetRawText(), Is.EqualTo(periods.GetRawText()));
            Assert.That((await Cli("gl", "period", "history", "--year", year)).GetArrayLength(), Is.EqualTo(openingMonth + 12));

            var january = periods[0];
            await Cli("gl", "period", openingMonth == 1 ? "close" : "reopen", january.GetProperty("id").GetString()!,
                "--version", january.GetProperty("version").GetString()!, "--reason", "Manual period decision",
                "--command-id", Guid.NewGuid().ToString());
            var manuallyChanged = await Cli("gl", "period", "list", "--year", year);
            await RunStarter();
            Assert.That((await Cli("gl", "period", "list", "--year", year)).GetRawText(), Is.EqualTo(manuallyChanged.GetRawText()));
            Assert.That((await Cli("gl", "period", "history", "--year", year)).GetArrayLength(), Is.EqualTo(openingMonth + 13));

            async Task<JsonElement> Cli(params string[] command)
            {
                using var output = new StringWriter(); using var error = new StringWriter();
                var status = await new CliApp(new StringReader(""), output, error).RunAsync(
                    ["--connection", settings.ConnectionString, "--actor", "period-reviewer", "--json", .. command]);
                Assert.That(status, Is.Zero, error.ToString());
                using var document = JsonDocument.Parse(output.ToString());
                return document.RootElement.Clone();
            }
            async Task RunStarter()
            {
                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
                Assert.That(root, Is.Not.Null);
                const string script = """
                    import { spawnSync } from 'node:child_process';
                    import { pathToFileURL } from 'node:url';
                    const { ensureOpeningFiscalYear } = await import(pathToFileURL(process.argv[1]).href);
                    process.exitCode = ensureOpeningFiscalYear(new Date(process.argv[3]), command => {
                        const result = spawnSync('dotnet', [process.argv[2], ...command], { encoding: 'utf8' });
                        if (result.status !== 0) process.stderr.write(result.stderr || result.stdout || 'CLI failed.');
                        return result;
                    });
                    """;
                var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var argument in new[] { "--input-type=module", "--eval", script,
                             Path.Combine(root!.FullName, "test-data", "test-companies", "v23", "fiscal-year.mjs"),
                             typeof(CliApp).Assembly.Location, today.ToString("O") }) start.ArgumentList.Add(argument);
                start.Environment["ConnectionStrings__Derp"] = settings.ConnectionString;
                using var process = Process.Start(start)!;
                var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                    await process.WaitForExitAsync(timeout.Token);
                    Assert.That(process.ExitCode, Is.Zero, await stderr + await stdout);
                }
                finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            }
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", settings.ConnectionString));
            await gl.Database.EnsureDeletedAsync();
        }
    }
}
