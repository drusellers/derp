using System.Text.Json;
using DERP.Migrations;
using DERP.Tax;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class TaxSettingsCommandTests
{
    [Test]
    public async Task Tax_rates_can_load_before_company_data_and_replay_without_touching_exemptions()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_cli_tax_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connection);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            async Task<(int Code, string Output, string Error)> Run(string input, params string[] args)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var code = await new CliApp(new StringReader(input), output, error).RunAsync(
                    ["--connection", connection, "--actor", "tax-starter-test", "--json", .. args]);
                return (code, output.ToString(), error.ToString());
            }
            async Task<JsonElement> Show()
            {
                var result = await Run("", "sales", "tax-settings", "show");
                Assert.That(result.Code, Is.Zero, result.Error);
                return JsonDocument.Parse(result.Output).RootElement.Clone();
            }
            var before = await Show();
            Assert.That(before.GetProperty("customers").GetArrayLength(), Is.Zero);
            var exemptions = await Run("[]", "config", "set", StubTaxOptions.ExemptionsKey, "--stdin", "--content-type", "application/json");
            Assert.That(exemptions.Code, Is.Zero, exemptions.Error);
            // Exemption-only changes do not invalidate the rate-section fingerprint.
            var request = JsonSerializer.Serialize(new
            {
                expectedVersion = before.GetProperty("ratesVersion").GetString(), shippingTaxable = true,
                rates = new[] { new StubTaxRate("US-TX", "sales", .03m, "US", "TX") }
            });
            var saved = await Run(request, "sales", "tax-settings", "save-rates", "--file", "-");
            Assert.That(saved.Code, Is.Zero, saved.Error);
            var after = await Show();
            Assert.That(after.GetProperty("values").GetProperty(StubTaxOptions.ExemptionsKey).GetProperty("value").GetString(), Is.EqualTo("[]"));
            var stale = await Run(request, "sales", "tax-settings", "save-rates", "--file", "-");
            Assert.That(stale.Code, Is.Not.Zero);
            var fresh = request.Replace(before.GetProperty("ratesVersion").GetString()!, after.GetProperty("ratesVersion").GetString()!);
            Assert.That((await Run(fresh, "sales", "tax-settings", "save-rates", "--file", "-")).Code, Is.Zero);
            Assert.That((await Show()).GetProperty("ratesVersion").GetString(), Is.EqualTo(after.GetProperty("ratesVersion").GetString()));
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var cleanup = new DERP.GL.GlDbContext(ModuleContexts.Options<DERP.GL.GlDbContext>("gl", connection));
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
