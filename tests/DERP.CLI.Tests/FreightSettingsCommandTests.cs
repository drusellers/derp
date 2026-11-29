using System.Text.Json;
using DERP.Migrations;
using DERP.OrderToCash;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class FreightSettingsCommandTests
{
    [Test]
    public async Task Catalog_can_load_before_company_data_and_replay_with_fresh_version()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_cli_carriers_" + Guid.NewGuid().ToString("N") }.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connection);
        try
        {
            foreach (var db in contexts) await db.Database.MigrateAsync();
            async Task<(int Code, string Output, string Error)> Run(string input, params string[] args)
            {
                var output = new StringWriter(); var error = new StringWriter();
                var code = await new CliApp(new StringReader(input), output, error).RunAsync(
                    ["--connection", connection, "--actor", "carriers-starter-test", "--json", .. args]);
                return (code, output.ToString(), error.ToString());
            }
            async Task<JsonElement> Show()
            {
                var result = await Run("", "sales", "freight-settings", "show");
                Assert.That(result.Code, Is.Zero, result.Error);
                return JsonDocument.Parse(result.Output).RootElement.Clone();
            }
            var before = await Show();
            Assert.That(before.GetProperty("warehouses").GetArrayLength(), Is.Zero);
            string Request(JsonElement snapshot) => JsonSerializer.Serialize(new
            {
                expectedVersion = snapshot.GetProperty("version").GetString(),
                carriers = FreightCatalog.Defaults, defaultServiceId = "three-day"
            }, FreightCatalog.Json);
            var saved = await Run(Request(before), "sales", "freight-settings", "save-catalog", "--file", "-");
            Assert.That(saved.Code, Is.Zero, saved.Error);
            var after = await Show();
            Assert.That(after.GetProperty("catalog").GetProperty("sourceEnvironment").GetString(), Is.EqualTo(""));
            Assert.That(after.GetProperty("origin").GetProperty("value").GetString(), Is.EqualTo(before.GetProperty("origin").GetProperty("value").GetString()));
            Assert.That(after.GetProperty("carriers").GetArrayLength(), Is.EqualTo(2));
            Assert.That((await Run(Request(before), "sales", "freight-settings", "save-catalog", "--file", "-")).Code, Is.Not.Zero);
            var replay = await Run(Request(after), "sales", "freight-settings", "save-catalog", "--file", "-");
            Assert.That(replay.Code, Is.Zero, replay.Error);
            Assert.That((await Show()).GetProperty("version").GetString(), Is.EqualTo(after.GetProperty("version").GetString()));
            var shipViaRequest = JsonSerializer.Serialize(new {
                expectedVersion = after.GetProperty("version").GetString(),
                policies = ShipViaCatalog.Defaults, defaultShipViaId = "standard"
            }, FreightCatalog.Json);
            var shipViaSaved = await Run(shipViaRequest, "sales", "freight-settings", "save-ship-via", "--file", "-");
            Assert.That(shipViaSaved.Code, Is.Zero, shipViaSaved.Error);
            var configured = await Show();
            Assert.That(configured.GetProperty("shipVia").GetProperty("sourceEnvironment").GetString(), Is.EqualTo(""));
            Assert.That(configured.GetProperty("defaultShipVia").GetProperty("value").GetString(), Is.EqualTo("standard"));
            Assert.That(configured.GetProperty("origin").GetProperty("value").GetString(), Is.EqualTo(after.GetProperty("origin").GetProperty("value").GetString()));
        }
        finally
        {
            foreach (var db in contexts) await db.DisposeAsync();
            await using var cleanup = new DERP.GL.GlDbContext(ModuleContexts.Options<DERP.GL.GlDbContext>("gl", connection));
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
