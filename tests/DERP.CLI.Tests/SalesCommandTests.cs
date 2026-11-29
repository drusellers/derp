using System.Globalization;
using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using DERP.Receivables;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

public sealed class SalesParsingTests
{
    [TestCase("sales", "--help")]
    [TestCase("sales", "order", "--help")]
    [TestCase("ar", "invoice", "--help")]
    [TestCase("ar", "receipt", "--help")]
    public async Task Help_is_offline(params string[] args)
    {
        var output = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, new StringWriter()).RunAsync(args);
        Assert.That(code, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
    }
    [TestCase("sales", "order", "create", "--id", "00000000-0000-0000-0000-000000000001", "--customer", "ACME", "--date", "2026-10-20")]
    [TestCase("sales", "order", "show", "invalid")]
    [TestCase("ar", "invoice", "unpost", "00000000-0000-0000-0000-000000000001")]
    [TestCase("ar", "receipt", "validate", "00000000-0000-0000-0000-000000000001")]
    [TestCase("ar", "invoice", "post", "00000000-0000-0000-0000-000000000001", "--date", "2026-10-20", "--command-id", "00000000-0000-0000-0000-000000000002")]
    public async Task Invalid_commands_fail_before_database_access(params string[] args)
    {
        var code = await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(args);
        Assert.That(code, Is.EqualTo(1));
    }
}

[TestFixture]
[NonParallelizable]
public sealed partial class SalesCommandPostgresTests
{
    private const string Date = "2026-10-20";
    private string databaseName = null!;
    private string connectionString = null!;
    private NpgsqlConnection admin = null!;
    private DbContext[] contexts = [];
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();
    private StockDbContext Stock => contexts.OfType<StockDbContext>().Single();
    private ReceivablesDbContext Ar => contexts.OfType<ReceivablesDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection);
        settings.Database = "postgres";
        admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        databaseName = "derp_cli_sales_" + Guid.NewGuid().ToString("N");
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin)) await command.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        connectionString = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
        await Ok("customer", "create", "--number", "ACME", "--name", "Acme [one]");
        await Ok("item", "create", "--number", "WIDGET", "--name", "Widget", "--standard-price", "999");
        await Ok("warehouse", "create", "--code", "MAIN", "--name", "Main stockroom");
        await Ok("terms", "create", "--code", "NET30", "--description", "Net 30", "--kind", "NetDays", "--days", "30");
        var financial = await Ok("sales", "financial-settings", "ACME");
        await Ok("sales", "set-financial-settings", "ACME", "--term", "NET30", "--credit-limit", "1000000",
            "--version", financial.GetProperty("settings").GetProperty("version").GetString()!);
        foreach (var account in new[] { ("1100", "Receivables", "Asset"), ("4000", "Revenue", "Revenue"), ("1000", "Cash", "Asset") })
        {
            await Ok("gl", "account", "create", account.Item1, "--name", account.Item2, "--type", account.Item3);
            await Ok("config", "set", "Sales:Accounts:" + account.Item2, "--value", account.Item1);
        }
        await Ok("stock", "receive", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "10", "--date", Date, "--reason", "Opening quantity for CLI test");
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
    public async Task Complete_split_shipping_invoicing_and_cash_loop_through_cli()
    {
        var (order, line) = await Order();
        Assert.That((await Ok("sales", "order", "actions", order)).GetArrayLength(), Is.EqualTo(8));
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        await Ok("sales", "order", "schedule", order, "--line", line, "--warehouse", "main", "--need-date", Date, "--command-id", Id());
        var shipment = await Ship(order, line, 6);
        Assert.That(shipment.GetProperty("createdBy").GetString(), Is.EqualTo("cli-sales-test"));
        var shipmentId = shipment.GetProperty("id").GetString()!;
        Assert.That((await Ok("sales", "shipment", "show", shipmentId)).GetProperty("lines")[0].GetProperty("stockMovementId").GetGuid(), Is.Not.EqualTo(Guid.Empty));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero); // Neither order nor shipping posts GL.
        var bill = await Prepare(order, line, 6);
        var invoice = bill.GetProperty("id").GetString()!;
        Assert.That(bill.GetProperty("total").GetDecimal(), Is.EqualTo(60)); // Explicit price, not item standard price 999.
        await Ok("ar", "invoice", "validate", invoice, "--actor", "");
        var posted = await Ok("ar", "invoice", "post", invoice, "--date", Date);
        var journal = await Gl.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == posted.GetProperty("journalEntryId").GetGuid());
        Assert.That(journal.Postings.Sum(p => p.Debit), Is.EqualTo(60));
        var receipt = await Receipt(20);
        await Ok("ar", "receipt", "post", receipt, "--date", Date);
        var before = await Ok("ar", "customer", "statement", "acme", "--as-of", Date);
        Assert.That(before.GetProperty("invoices")[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(60));
        Assert.That(before.GetProperty("receipts")[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(20));
        await Apply(receipt, invoice, 20);
        Assert.That((await Ok("ar", "customer", "statement", "ACME", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.EqualTo(40));
        Assert.That((await Ok("ar", "reconcile", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
        Assert.That((await Ok("sales", "order", "fulfillment", order)).GetProperty("progress").GetString(), Is.EqualTo("PartiallyShipped"));
        Assert.That((await Run(["sales", "order", "close", order, "--command-id", Id()])).Code, Is.EqualTo(2));
        var second = (await Prepare(order)).GetProperty("id").GetString()!;
        await Ok("ar", "invoice", "post", second, "--date", Date);
        Assert.That((await Run(["sales", "order", "close", order, "--command-id", Id()])).Code, Is.EqualTo(2)); // Billing alone cannot close.
        await Ship(order, line, 4);
        await Ok("sales", "order", "close", order, "--command-id", Id()); // No requirement to be paid.
        var final = await Receipt(80);
        await Ok("ar", "receipt", "post", final, "--date", Date);
        await Apply(final, invoice, 40);
        await Apply(final, second, 40);
        Assert.That((await Ok("sales", "order", "lineage", order)).GetProperty("settlement").GetString(), Is.EqualTo("Settled"));
        Assert.That((await Ok("sales", "order", "fulfillment", order)).GetProperty("progress").GetString(), Is.EqualTo("FullyShipped"));
        Assert.That((await Ok("ar", "customer", "statement", "ACME", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.Zero);
        Assert.That((await Ok("ar", "reconcile", "--as-of", Date)).GetProperty("subledger").GetDecimal(), Is.Zero);
        Assert.That((await Ok("ar", "reconcile", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
        Assert.That((await Ok("ar", "reconcile", "--as-of", "2026-10-19")).GetProperty("subledger").GetDecimal(), Is.Zero);
        Assert.That(await Stock.Movements.Where(m => m.Kind == StockMovementKind.Issue).SumAsync(m => m.Quantity), Is.EqualTo(10));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(4));
        Assert.That((await Ok("ar", "receipt", "applications", final)).GetArrayLength(), Is.EqualTo(2));
        Assert.That((await Ok("ar", "invoice", "applications", invoice)).GetArrayLength(), Is.EqualTo(2));
        Assert.That((await Ok("sales", "order", "history", order)).GetArrayLength(), Is.GreaterThan(5));
        var human = await Run(["sales", "order", "show", order, "--json", "false"]);
        Assert.That(human.Code, Is.Zero, human.Error);
    }

    [Test]
    public async Task Stable_ids_and_document_date_posting_replays_do_not_duplicate_effects()
    {
        var (order, line) = await Order();
        var submit = Id();
        for (var i = 0; i < 2; i++) await Ok("sales", "order", "submit", order, "--command-id", submit);
        var shipmentId = Id();
        await Ship(order, line, 10, shipmentId);
        await Ship(order, line, 10, shipmentId);
        Assert.That((await Run(["sales", "order", "allocate-and-ship", order, "--id", shipmentId, "--date", Date, "--file", "-"], Shipping(line, 9))).Code, Is.EqualTo(2));
        var invoice = Id();
        await Prepare(order, id: invoice);
        await Prepare(order, id: invoice);
        var first = await Ok("ar", "invoice", "post", invoice, "--date", Date);
        var replay = await Ok("ar", "invoice", "post", invoice, "--date", Date);
        Assert.That(replay.GetProperty("journalEntryId").GetGuid(), Is.EqualTo(first.GetProperty("journalEntryId").GetGuid()));
        Assert.That((await Run(["ar", "invoice", "post", invoice, "--date", "2026-10-21"])).Code, Is.EqualTo(2));
        var receipt = Id();
        await Receipt(100, receipt);
        await Receipt(100, receipt);
        for (var i = 0; i < 2; i++) await Ok("ar", "receipt", "post", receipt, "--date", Date);
        var app = Id();
        for (var i = 0; i < 2; i++) await Apply(receipt, invoice, 100, app);
        Assert.That(await Stock.Movements.CountAsync(m => m.Kind == StockMovementKind.Issue), Is.EqualTo(1));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2));
        Assert.That(await Ar.Applications.CountAsync(), Is.EqualTo(1));
        Assert.That((await Run(["sales", "order", "submit", order, "--command-id", submit, "--actor", "another"])).Code, Is.EqualTo(2));
        Assert.That((await Run(["ar", "receipt", "apply", receipt, "--invoice", invoice, "--date", Date, "--amount", "99", "--id", app])).Code, Is.EqualTo(2));
    }

    [Test]
    public async Task Previews_do_not_reserve_or_write_and_insufficient_stock_and_overbilling_are_blocked()
    {
        var (order, line) = await Order();
        var args = new[] { "sales", "order", "preview-allocate-and-ship", order, "--date", Date, "--file", "-", "--actor", "" };
        var draftPreview = await Run(args, Shipping(line, 1));
        Assert.That(draftPreview.Code, Is.EqualTo(2));
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        var before = await Ok("sales", "order", "show", order);
        Assert.That((await Run(args, Shipping(line, 6))).Code, Is.Zero);
        await Ok("ar", "invoice", "preview-prepare", "--order", order, "--actor", "");
        await Ok("sales", "order", "preview-schedule", order, "--line", line, "--warehouse", "MAIN", "--need-date", Date);
        Assert.That((await Ok("sales", "order", "show", order)).GetProperty("version").GetString(), Is.EqualTo(before.GetProperty("version").GetString()));
        Assert.That(await Stock.Movements.CountAsync(m => m.Kind == StockMovementKind.Issue), Is.Zero);
        Assert.That((await Ok("ar", "invoice", "list")).GetArrayLength(), Is.Zero);
        var blocked = await Run(["sales", "order", "allocate-and-ship", order, "--id", Id(), "--date", Date, "--file", "-"], Shipping(line, 11));
        Assert.That(blocked.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(blocked.Output).RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
        var (other, otherLine) = await Order();
        await Ok("sales", "order", "submit", other, "--command-id", Id());
        await Ship(order, line, 10);
        Assert.That((await Run(["sales", "order", "allocate-and-ship", other, "--id", Id(), "--date", Date, "--file", "-"], Shipping(otherLine, 1))).Code, Is.EqualTo(2));
        await Prepare(order);
        Assert.That((await Run(["ar", "invoice", "prepare", "--id", Id(), "--order", order, "--date", Date, "--due", "2026-11-20"])).Code, Is.EqualTo(2));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Draft_cancellation_releases_split_billing_and_posted_invoice_is_immutable()
    {
        var (order, line) = await Order();
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        var invoice = (await Prepare(order, line, 4)).GetProperty("id").GetString()!;
        await Ok("ar", "invoice", "preview-cancel", invoice);
        var cancel = Id();
        for (var i = 0; i < 2; i++) await Ok("ar", "invoice", "cancel", invoice, "--command-id", cancel, "--reason", "Replace draft");
        Assert.That((await Ok("ar", "invoice", "show", invoice)).GetProperty("status").GetString(), Is.EqualTo("Cancelled"));
        var replacement = await Prepare(order);
        Assert.That(replacement.GetProperty("total").GetDecimal(), Is.EqualTo(100));
        var posted = replacement.GetProperty("id").GetString()!;
        await Ok("ar", "invoice", "post", posted, "--date", Date);
        Assert.That((await Run(["ar", "invoice", "cancel", posted, "--command-id", Id(), "--reason", "No"])).Code, Is.EqualTo(2));
    }

    [Test]
    public async Task Applications_enforce_customer_date_and_balances_without_additional_journals()
    {
        var (order, _) = await Order();
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        var invoice = (await Prepare(order)).GetProperty("id").GetString()!;
        await Ok("ar", "invoice", "post", invoice, "--date", Date);
        var receipt = await Receipt(20);
        Assert.That((await Run(["ar", "receipt", "apply", receipt, "--id", Id(), "--invoice", invoice, "--amount", "20", "--date", Date])).Code, Is.EqualTo(2));
        await Ok("ar", "receipt", "post", receipt, "--date", Date);
        foreach (var (amount, date) in new[] { ("21", Date), ("20", "2026-10-19"), ("1.001", Date) })
            Assert.That((await Run(["ar", "receipt", "apply", receipt, "--id", Id(), "--invoice", invoice, "--amount", amount, "--date", date])).Code, Is.EqualTo(2));
        await Ok("customer", "create", "--number", "OTHER", "--name", "Other");
        var other = Id();
        await Ok("ar", "receipt", "create", "--id", other, "--customer", "OTHER", "--date", Date, "--amount", "20", "--reference", "Other");
        await Ok("ar", "receipt", "post", other, "--date", Date);
        Assert.That((await Run(["ar", "receipt", "apply", other, "--id", Id(), "--invoice", invoice, "--amount", "20", "--date", Date])).Code, Is.EqualTo(2));
        var journals = await Gl.JournalEntries.CountAsync();
        await Apply(receipt, invoice, 20);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(journals));
        Assert.That((await Ok("ar", "receipt", "applications", receipt)).GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public async Task Environment_mapping_flag_precedence_missing_records_and_invalid_selection_files()
    {
        foreach (var args in new[] { new[] { "sales", "order", "show", Id() }, new[] { "sales", "shipment", "show", Id() }, new[] { "ar", "invoice", "show", Id() }, new[] { "ar", "receipt", "show", Id() } })
            Assert.That((await Run(args)).Code, Is.EqualTo(3));
        await Ok("config", "set", "Sales:Accounts:Receivables", "--environment", "Test", "--value", "missing");
        Assert.That((await Run(["ar", "reconcile", "--as-of", Date, "--environment", "Test"])).Code, Is.EqualTo(3));
        await Ok("ar", "reconcile", "--as-of", Date, "--environment", "Test", "--ar-account", "1100");
        await Ok("ar", "reconcile", "--as-of", Date, "--environment", "test");
        Assert.That((await Run(["ar", "reconcile", "--as-of", Date, "--ar-account", "1000"])).Code, Is.EqualTo(2));
        var (order, line) = await Order();
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        foreach (var invalid in new[] { "[]", "null", "[null]", "[{}]", "[{\"orderLineId\":\"" + line + "\",\"warehouse\":\"MAIN\",\"quantity\":1,\"typo\":1}]" })
            Assert.That((await Run(["sales", "order", "allocate-and-ship", order, "--id", Id(), "--date", Date, "--file", "-"], invalid)).Code, Is.EqualTo(2));
        Assert.That((await Run(["ar", "invoice", "prepare", "--id", Id(), "--order", order, "--date", Date, "--due", "2026-11-20", "--file", "-"], "[]")).Code, Is.EqualTo(2));
        var duplicate = JsonSerializer.Serialize(new[] { new { orderLineId = line, warehouse = "MAIN", quantity = 1m }, new { orderLineId = line, warehouse = "main", quantity = 1m } });
        Assert.That((await Run(["sales", "order", "allocate-and-ship", order, "--id", Id(), "--date", Date, "--file", "-"], duplicate)).Code, Is.EqualTo(2));
        Assert.That(await Stock.Movements.CountAsync(m => m.Kind == StockMovementKind.Issue), Is.Zero);
    }

    [Test]
    public async Task Rejected_orders_revision_cancellation_filters_and_input_safety()
    {
        var id = Id();
        await Ok("sales", "order", "create", "--id", id, "--command-id", Id(), "--customer", "ACME", "--date", Date);
        Assert.That((await Run(["sales", "order", "submit", id, "--command-id", Id()])).Code, Is.EqualTo(2));
        Assert.That((await Ok("sales", "order", "show", id)).GetProperty("status").GetString(), Is.EqualTo("Draft"));
        await Ok("sales", "order", "add-line", id, "--command-id", Id(), "--item", "WIDGET", "--quantity", "1", "--unit-price", "5");
        var pending = await Run(["sales", "order", "submit", id, "--command-id", Id()]);
        Assert.That(pending.Code, Is.Zero);
        var submission = JsonDocument.Parse(pending.Output).RootElement;
        Assert.That((await Ok("sales", "order", "show", id)).GetProperty("status").GetString(), Is.EqualTo("PendingApproval"));
        await Ok("sales", "order", "return", id, "--command-id", Id(), "--version", submission.GetProperty("orderVersion").GetString()!,
            "--submission", submission.GetProperty("id").GetString()!, "--reason", "Correct draft");
        await Ok("sales", "order", "revise", id, "--command-id", Id());
        await Ok("sales", "order", "cancel", id, "--command-id", Id(), "--reason", "No longer needed");
        Assert.That((await Ok("sales", "order", "list", "--status", "Cancelled", "--limit", "1")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok("sales", "order", "list", "--offset", "1")).GetArrayLength(), Is.Zero);
        Assert.That((await Run(["ar", "invoice", "list", "--limit", "0"])).Code, Is.EqualTo(2));
        Assert.That((await Run(["ar", "receipt", "create", "--id", Id(), "--customer", "ACME", "--date", Date, "--amount", "1", "--reference", "No actor", "--actor", ""])).Code, Is.EqualTo(2));
        Assert.That((await Run(["sales", "order", "create", "--id", Guid.Empty.ToString(), "--command-id", Id(), "--customer", "ACME", "--date", Date])).Code, Is.EqualTo(2));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await Receipt(12.34m);
            Assert.That((await Run(["ar", "receipt", "create", "--id", Id(), "--customer", "ACME", "--date", Date, "--amount", "12,34", "--reference", "Invalid decimal"])).Code, Is.EqualTo(2));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private async Task<(string Order, string Line)> Order()
    {
        var id = Id();
        await Ok("sales", "order", "create", "--id", id, "--command-id", Id(), "--customer", "acme", "--date", Date);
        await Ok("sales", "order", "add-line", id, "--command-id", Id(), "--item", "widget", "--quantity", "10", "--unit-price", "10");
        var line = (await Ok("sales", "order", "show", id)).GetProperty("lines")[0].GetProperty("id").GetString()!;
        await Ok("sales", "order", "schedule", id, "--line", line, "--warehouse", "MAIN", "--need-date", Date, "--command-id", Id());
        return (id, line);
    }
    private static string Shipping(string line, decimal quantity) => JsonSerializer.Serialize(new[] { new { orderLineId = line, warehouse = "main", quantity } });
    private async Task<JsonElement> Ship(string order, string line, decimal quantity, string? id = null, bool allocate = true)
    {
        var result = await Run(["sales", "order", allocate ? "allocate-and-ship" : "ship", order, "--id", id ?? Id(), "--date", Date, "--file", "-"], Shipping(line, quantity));
        Assert.That(result.Code, Is.Zero, result.Output + result.Error);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }
    private async Task<JsonElement> Prepare(string order, string? line = null, decimal quantity = 0, string? id = null)
    {
        var args = new List<string> { "ar", "invoice", "prepare", "--id", id ?? Id(), "--order", order, "--date", Date, "--due", "2026-11-20" };
        if (line is not null) args.AddRange(["--file", "-"]);
        var result = await Run(args.ToArray(), line is null ? "" : JsonSerializer.Serialize(new[] { new { orderLineId = line, quantity } }));
        Assert.That(result.Code, Is.Zero, result.Output + result.Error);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }
    private async Task<string> Receipt(decimal amount, string? id = null) => (await Ok("ar", "receipt", "create", "--id", id ?? Id(), "--customer", "ACME", "--date", Date,
        "--amount", amount.ToString(CultureInfo.InvariantCulture), "--reference", "Bank transfer")).GetProperty("id").GetString()!;
    private Task<JsonElement> Apply(string receipt, string invoice, decimal amount, string? id = null) => Ok("ar", "receipt", "apply", receipt, "--invoice", invoice,
        "--id", id ?? Id(), "--date", Date, "--amount", amount.ToString(CultureInfo.InvariantCulture));
    private static string Id() => Guid.NewGuid().ToString();
    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Output + result.Error);
        Assert.That(result.Error, Is.Empty);
        var document = JsonDocument.Parse(result.Output).RootElement.Clone();
        // Existing posting scenarios complete both steps; direct Run calls test submission itself.
        if (args.Length >= 4 && args[1] == "order" && args[2] == "submit")
        {
            var shown = await Ok(args[0], "order", "show", args[3]);
            if (shown.GetProperty("status").GetString() == "PendingApproval")
                await Ok(args[0], "order", "approve", args[3], "--command-id", Id(),
                    "--version", shown.GetProperty("version").GetString()!,
                    "--submission", document.GetProperty("id").GetString()!);
        }
        return document;
    }
    private async Task<(int Code, string Output, string Error)> Run(string[] args, string stdin = "")
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var options = new List<string> { "--connection", connectionString, "--json" };
        if (!args.Contains("--actor")) options.AddRange(["--actor", "cli-sales-test"]);
        options.AddRange(args);
        var code = await new CliApp(new StringReader(stdin), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
