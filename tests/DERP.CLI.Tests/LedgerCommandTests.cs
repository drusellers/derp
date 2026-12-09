using System.Text.Json;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class LedgerCommandTests
{
    [Test]
    public async Task Explicit_setup_show_and_actor_bound_replay_work_without_onboarding_or_periods()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING")
            ?? "Host=localhost;Port=54329;Username=derp;Password=derp") { Database = "derp_ledger_cli_" + Guid.NewGuid().ToString("N") };
        await using var db = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(settings.ConnectionString).Options);
        await db.Database.EnsureCreatedAsync();
        try
        {
            var request = new InitializeFinancialBooks(Guid.NewGuid(), Guid.NewGuid(), "CLI company", Guid.NewGuid(), "US Primary",
                Guid.NewGuid(), "US chart", Guid.NewGuid(), "Calendar year");
            var json = JsonSerializer.Serialize(request, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            async Task<(int Code, string Output, string Error)> Run(string input, params string[] command)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var code = await new CliApp(new StringReader(input), output, error).RunAsync(
                    ["--connection", settings.ConnectionString, "--actor", "ledger-cli", "--json", .. command]);
                return (code, output.ToString(), error.ToString());
            }
            var absent = await Run("", "gl", "ledger", "show");
            Assert.That(absent.Code, Is.Zero, absent.Error);
            Assert.That(absent.Output.Trim(), Is.EqualTo("null"));
            for (var i = 0; i < 2; i++)
            {
                var created = await Run(json, "gl", "ledger", "initialize", "--file", "-");
                Assert.That(created.Code, Is.Zero, created.Error);
                using var parsed = JsonDocument.Parse(created.Output);
                Assert.That(parsed.RootElement.GetProperty("ledger").GetProperty("id").GetGuid(), Is.EqualTo(request.LedgerId));
            }
            var shown = await Run("", "gl", "ledger", "show");
            Assert.That(shown.Code, Is.Zero, shown.Error);
            Assert.That(shown.Output, Does.Contain("US Primary"));
            var unsupported = await Run(json.Replace("USD", "EUR"), "gl", "ledger", "initialize", "--file", "-");
            Assert.That(unsupported.Code, Is.EqualTo(2));
            Assert.That(unsupported.Error, Does.Contain("USD accrual"));
            Assert.That(await db.Accounts.CountAsync(), Is.Zero);
            Assert.That(await db.AccountingPeriods.CountAsync(), Is.Zero);
            Assert.That(await db.FinancialBooksOperations.CountAsync(), Is.EqualTo(1));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
