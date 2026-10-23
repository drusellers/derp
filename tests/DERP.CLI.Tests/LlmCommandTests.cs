using System.Text.Json;
using DERP.Llm;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

[NonParallelizable]
public sealed class LlmCommandTests
{
    [TestCase("llm", "--help")]
    [TestCase("llm", "catalog", "refresh", "--help")]
    [TestCase("llm", "catalog", "status", "--help")]
    public async Task Help_is_offline(params string[] args)
    {
        var output = new StringWriter(); var error = new StringWriter();
        Assert.That(await new CliApp(new StringReader(""), output, error).RunAsync(args), Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
        Assert.That(error.ToString(), Is.Empty);
    }

    [Test]
    public async Task Refresh_requires_an_actor_before_network_or_database_access()
    {
        var previous = Environment.GetEnvironmentVariable("DERP_ACTOR");
        try
        {
            Environment.SetEnvironmentVariable("DERP_ACTOR", null);
            var error = new StringWriter();
            var code = await new CliApp(new StringReader(""), new StringWriter(), error).RunAsync(
                ["llm", "catalog", "refresh", "--connection", "Host=unused", "--json"]);
            Assert.That(code, Is.EqualTo(2));
            Assert.That(error.ToString(), Does.Contain("Writes require --actor"));
        }
        finally { Environment.SetEnvironmentVariable("DERP_ACTOR", previous); }
    }

    [Test]
    public async Task Status_reads_a_shared_catalog_without_an_actor_or_network()
    {
        var settings = new NpgsqlConnectionStringBuilder(ModuleContexts.DesignTimeConnection) { Database = "derp_llm_cli_" + Guid.NewGuid().ToString("N") };
        await using var db = new LlmDbContext(ModuleContexts.Options<LlmDbContext>("llm", settings.ConnectionString));
        try
        {
            await db.Database.MigrateAsync();
            db.CatalogStates.Add(new() { Id = Guid.NewGuid(), ContentHash = "test-hash", LastSuccess = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            var output = new StringWriter(); var error = new StringWriter();
            var code = await new CliApp(new StringReader(""), output, error).RunAsync(
                ["llm", "catalog", "status", "--connection", settings.ConnectionString, "--json"]);
            Assert.That(code, Is.Zero, error.ToString());
            using var result = JsonDocument.Parse(output.ToString());
            Assert.That(result.RootElement.GetProperty("contentHash").GetString(), Is.EqualTo("test-hash"));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
