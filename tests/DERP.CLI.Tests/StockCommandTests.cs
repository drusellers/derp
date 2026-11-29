using System.Globalization;
using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

public sealed class StockParsingTests
{
    [TestCase("stock", "--help")]
    [TestCase("stock", "movement", "--help")]
    [TestCase("stock", "receive", "--help")]
    [TestCase("stock", "graph", "--help")]
    public async Task Help_is_offline(params string[] args)
    {
        var output = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, new StringWriter()).RunAsync(args);
        Assert.That(code, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
    }

    [TestCase("stock", "receive", "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "1", "--date", "2026-10-20", "--reason", "No id")]
    [TestCase("stock", "on-hand", "--item", "WIDGET")]
    [TestCase("stock", "on-hand", "--item", "WIDGET", "--warehouse", "MAIN", "--as-of", "2026-10-20")]
    [TestCase("stock", "adjust", "--quantity", "1")]
    [TestCase("stock", "movement", "show", "not-a-uuid")]
    [TestCase("stock", "movement", "delete", "00000000-0000-0000-0000-000000000001")]
    public async Task Invalid_or_unsafe_commands_are_usage_errors(params string[] args)
    {
        var code = await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(args);
        Assert.That(code, Is.EqualTo(1));
    }
}

[TestFixture]
[NonParallelizable]
public sealed class StockCommandPostgresTests
{
    private const string Date = "2026-10-20";
    private string databaseName = null!;
    private string connectionString = null!;
    private NpgsqlConnection admin = null!;
    private DbContext[] contexts = [];
    private StockDbContext Db => contexts.OfType<StockDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection);
        settings.Database = "postgres";
        admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        databaseName = "derp_cli_stock_" + Guid.NewGuid().ToString("N");
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin)) await command.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        connectionString = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        await Ok("item", "create", "--number", "WIDGET", "--name", "Original item", "--stocking-unit", "KG");
        await Ok("warehouse", "create", "--code", "MAIN", "--name", "Main stockroom");
        await Ok("warehouse", "create", "--code", "OTHER", "--name", "Other stockroom");
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (var context in contexts) await context.DisposeAsync();
        if (admin is not null)
        {
            if (databaseName is not null)
            {
                await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", admin);
                await command.ExecuteNonQueryAsync();
            }
            await admin.DisposeAsync();
        }
    }

    [Test]
    public async Task Complete_quantity_loop_preserves_transfer_atomicity_auditing_and_no_gl_effects()
    {
        Assert.That(await OnHand("MAIN"), Is.Zero);
        var received = await Receive(10);
        Assert.That(received.GetProperty("stockingUnit").GetString(), Is.EqualTo("KG"));
        Assert.That(received.GetProperty("createdBy").GetString(), Is.EqualTo("cli-stock-test"));
        await Ok("stock", "issue", "--id", Id(), "--item", "widget", "--warehouse", "main", "--quantity", "3", "--date", Date, "--reason", "Consumed");
        await Ok("stock", "transfer", "--id", Id(), "--item", "WIDGET", "--from", "MAIN", "--to", "OTHER", "--quantity", "2", "--date", Date, "--reason", "Move");
        Assert.That(await OnHand("MAIN"), Is.EqualTo(5));
        Assert.That(await OnHand("OTHER"), Is.EqualTo(2));
        await Ok("stock", "adjust", "--id", Id(), "--item", "WIDGET", "--warehouse", "OTHER", "--delta", "-0.5", "--date", Date, "--reason", "Count correction");
        await Ok("stock", "adjust", "--id", Id(), "--item", "WIDGET", "--warehouse", "OTHER", "--delta", "0.25", "--date", Date, "--reason", "Count correction");
        Assert.That(await OnHand("OTHER"), Is.EqualTo(1.75));
        Assert.That(await Db.Movements.CountAsync(), Is.EqualTo(5));
        Assert.That(await Db.Movements.CountAsync(m => m.Kind == StockMovementKind.Transfer), Is.EqualTo(1));
        Assert.That(await contexts.OfType<GlDbContext>().Single().JournalEntries.CountAsync(), Is.Zero);
        var shown = await Ok("stock", "movement", "show", received.GetProperty("id").GetString()!, "--actor", "");
        Assert.That(shown.GetProperty("quantity").GetDecimal(), Is.EqualTo(10));
        var human = await Run(["stock", "movement", "show", received.GetProperty("id").GetString()!, "--json", "false"]);
        Assert.That(human.Code, Is.Zero, human.Error);
    }

    [Test]
    public async Task Previews_are_read_only_current_evaluations_and_blocked_postings_retain_no_movement()
    {
        var blocked = await Run(["stock", "preview-issue", "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "1", "--date", Date, "--reason", "Preview", "--actor", ""]);
        Assert.That(blocked.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(blocked.Output).RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
        Assert.That(await Db.Movements.CountAsync(), Is.Zero);
        var ready = await Ok("stock", "preview-receive", "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "2", "--date", Date, "--reason", "Preview", "--actor", "");
        Assert.That(ready.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("posted"));
        Assert.That(await Db.Movements.CountAsync(), Is.Zero);
        await Receive(2);
        await Ok("stock", "preview-transfer", "--item", "WIDGET", "--from", "MAIN", "--to", "OTHER", "--quantity", "2", "--date", Date, "--reason", "Preview");
        await Ok("stock", "preview-adjust", "--item", "WIDGET", "--warehouse", "MAIN", "--delta", "-2", "--date", Date, "--reason", "Preview");
        var failed = await Run(["stock", "issue", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "3", "--date", Date, "--reason", "Too much"]);
        Assert.That(failed.Code, Is.EqualTo(2));
        Assert.That(failed.Error, Is.Empty);
        Assert.That(JsonDocument.Parse(failed.Output).RootElement.GetProperty("evaluation").GetProperty("steps").GetArrayLength(), Is.GreaterThan(0));
        Assert.That(await Db.Movements.CountAsync(), Is.EqualTo(1));
        Assert.That(await OnHand("MAIN"), Is.EqualTo(2));
        Assert.That(await OnHand("OTHER"), Is.Zero);
    }

    [Test]
    public async Task Retained_evidence_and_idempotency_do_not_change_when_master_labels_change()
    {
        var id = Id();
        var original = await Receive(5, id);
        await Receive(5, id);
        Assert.That(await Db.Movements.CountAsync(), Is.EqualTo(1));
        Assert.That((await Run(ReceiveArgs("6", id))).Code, Is.EqualTo(2));
        Assert.That((await Run(ReceiveArgs("5", id).Concat(new[] { "--actor", "other-actor" }).ToArray())).Code, Is.EqualTo(2));
        await Ok("item", "update", "WIDGET", "--number", "RENAMED", "--name", "Current item");
        await Ok("warehouse", "update", "MAIN", "--code", "RENAMED-LOC", "--name", "Current warehouse");
        var evidence = await Ok("stock", "movement", "evidence", id);
        Assert.That(evidence.GetProperty("ItemNumber").GetString(), Is.EqualTo("WIDGET"));
        Assert.That(evidence.GetProperty("ItemName").GetString(), Is.EqualTo("Original item"));
        Assert.That(evidence.GetProperty("DestinationWarehouseCode").GetString(), Is.EqualTo("MAIN"));
        Assert.That(evidence.GetProperty("DestinationOnHand").GetDecimal(), Is.Zero);
        Assert.That(evidence.GetProperty("Evaluation").GetProperty("Outcome").GetString(), Is.EqualTo("posted"));
        var shown = await Ok("stock", "movement", "show", id);
        // PostgreSQL jsonb normalizes property order/whitespace on persistence.
        using var originalEvidence = JsonDocument.Parse(original.GetProperty("evidence").GetString()!);
        using var storedEvidence = JsonDocument.Parse(shown.GetProperty("evidence").GetString()!);
        Assert.That(JsonElement.DeepEquals(storedEvidence.RootElement, originalEvidence.RootElement), Is.True);
        Assert.That((await Ok("stock", "on-hand", "--item", "RENAMED", "--warehouse", "RENAMED-LOC")).GetProperty("onHand").GetDecimal(), Is.EqualTo(5));
    }

    [Test]
    public async Task Inactive_warehouses_can_be_drained_but_cannot_receive()
    {
        await Receive(5);
        await Ok("warehouse", "deactivate", "MAIN");
        Assert.That(await OnHand("MAIN"), Is.EqualTo(5));
        Assert.That((await Run(ReceiveArgs("1", Id()))).Code, Is.EqualTo(2));
        Assert.That((await Run(["stock", "adjust", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--delta", "1", "--date", Date, "--reason", "Incoming"])).Code, Is.EqualTo(2));
        await Ok("stock", "issue", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "1", "--date", Date, "--reason", "Drain");
        await Ok("stock", "adjust", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--delta", "-1", "--date", Date, "--reason", "Drain");
        await Ok("stock", "transfer", "--id", Id(), "--item", "WIDGET", "--from", "MAIN", "--to", "OTHER", "--quantity", "3", "--date", Date, "--reason", "Drain");
        Assert.That(await OnHand("MAIN"), Is.Zero);
        Assert.That(await OnHand("OTHER"), Is.EqualTo(3));
        var back = await Run(["stock", "transfer", "--id", Id(), "--item", "WIDGET", "--from", "OTHER", "--to", "MAIN", "--quantity", "1", "--date", Date, "--reason", "Incoming"]);
        Assert.That(back.Code, Is.EqualTo(2));
        Assert.That(await OnHand("OTHER"), Is.EqualTo(3));
    }

    [Test]
    public async Task Listing_filters_are_inclusive_and_balances_always_include_all_business_dates()
    {
        var first = await Receive(2, date: "2026-10-01");
        await Receive(3, date: "2026-10-31");
        await Receive(4, date: "2027-01-01");
        Assert.That(await OnHand("MAIN"), Is.EqualTo(9));
        var selected = await Ok("stock", "movement", "list", "--item", "widget", "--warehouse", "main", "--kind", "receipt", "--from", "2026-10-01", "--to", "2026-10-31");
        Assert.That(selected.GetArrayLength(), Is.EqualTo(2));
        Assert.That(selected[0].GetProperty("id").GetGuid(), Is.EqualTo(first.GetProperty("id").GetGuid()));
        Assert.That((await Ok("stock", "movement", "list", "--limit", "1", "--offset", "2")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok("stock", "movement", "list", "--kind", "Issue")).GetArrayLength(), Is.Zero);
        var transfer = Id();
        await Ok("stock", "transfer", "--id", transfer, "--item", "WIDGET", "--from", "MAIN", "--to", "OTHER", "--quantity", "1", "--date", Date, "--reason", "Move");
        foreach (var warehouse in new[] { "MAIN", "OTHER" })
            Assert.That((await Ok("stock", "movement", "list", "--warehouse", warehouse, "--kind", "Transfer"))[0].GetProperty("id").GetString(), Is.EqualTo(transfer));
    }

    [Test]
    public async Task Invalid_inputs_fail_without_rounding_writes_or_unstructured_errors()
    {
        var invalid = new List<string[]>();
        foreach (var amount in new[] { "0", "-1", "1.00001", "1000000000000000", "1,25" }) invalid.Add(ReceiveArgs(amount, Id()));
        invalid.Add(ReceiveArgs("1", Guid.Empty.ToString()));
        invalid.Add(ReceiveArgs("1", Id(), date: "10/20/2026"));
        invalid.Add(ReceiveArgs("1", Id()).Concat(new[] { "--actor", "" }).ToArray());
        invalid.Add(["stock", "adjust", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--delta", "0", "--date", Date, "--reason", "Invalid"]);
        invalid.Add(["stock", "transfer", "--id", Id(), "--item", "WIDGET", "--from", "MAIN", "--to", "main", "--quantity", "1", "--date", Date, "--reason", "Invalid"]);
        invalid.Add(["stock", "receive", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "1", "--date", Date, "--reason", new string('x', 201)]);
        invalid.Add(["stock", "movement", "list", "--limit", "0"]);
        invalid.Add(["stock", "movement", "list", "--offset", "-1"]);
        invalid.Add(["stock", "movement", "list", "--from", "2026-10-31", "--to", "2026-10-01"]);
        foreach (var args in invalid)
        {
            var result = await Run(args);
            Assert.That(result.Code, Is.EqualTo(2), string.Join(' ', args));
            Assert.That(result.Output, Is.Empty);
            Assert.That(JsonDocument.Parse(result.Error).RootElement.GetProperty("code").GetInt32(), Is.EqualTo(2));
        }
        Assert.That(await Db.Movements.CountAsync(), Is.Zero);
        Assert.That((await Run(["stock", "movement", "show", Id()])).Code, Is.EqualTo(3));
        Assert.That((await Run(["stock", "on-hand", "--item", "missing", "--warehouse", "MAIN"])).Code, Is.EqualTo(3));
        Assert.That((await Run(["stock", "on-hand", "--item", "WIDGET", "--warehouse", "missing"])).Code, Is.EqualTo(3));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await Receive(1.2345m);
            Assert.That(await OnHand("MAIN"), Is.EqualTo(1.2345m));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private async Task<decimal> OnHand(string warehouse) => (await Ok("stock", "on-hand", "--item", "WIDGET", "--warehouse", warehouse, "--actor", "")).GetProperty("onHand").GetDecimal();
    private static string Id() => Guid.NewGuid().ToString();
    private static string[] ReceiveArgs(string quantity, string id, string date = Date) => ["stock", "receive", "--id", id, "--item", "widget", "--warehouse", "main", "--quantity", quantity, "--date", date, "--reason", "Opening stock"];
    private Task<JsonElement> Receive(decimal quantity, string? id = null, string date = Date) => Ok(ReceiveArgs(quantity.ToString(CultureInfo.InvariantCulture), id ?? Id(), date));
    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Output + result.Error);
        Assert.That(result.Error, Is.Empty);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }
    private async Task<(int Code, string Output, string Error)> Run(string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var options = new List<string> { "--connection", connectionString, "--json" };
        if (!args.Contains("--actor")) options.AddRange(["--actor", "cli-stock-test"]);
        options.AddRange(args);
        var code = await new CliApp(new StringReader(""), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
