using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.CLI.Tests;

public sealed class PurchasingParsingTests
{
    [TestCase("planning", "proposals", "--help")]
    [TestCase("planning", "proposals", "convert", "--help")]
    [TestCase("planning", "proposals", "refresh", "--help")]
    [TestCase("planning", "shortages", "--help")]
    [TestCase("purchasing", "order", "schedule", "--help")]
    [TestCase("purchasing", "order", "preview-schedule", "--help")]
    [TestCase("purchasing", "supplier-item", "set", "--help")]
    [TestCase("purchasing", "supplier-item", "list", "--help")]
    [TestCase("purchasing", "--help")]
    [TestCase("purchasing", "order", "--help")]
    [TestCase("ap", "invoice", "create", "--help")]
    [TestCase("ap", "invoice", "bill-options", "--help")]
    [TestCase("ap", "invoice", "--help")]
    [TestCase("ap", "payment", "--help")]
    public async Task Help_is_offline(params string[] args)
    {
        var output = new StringWriter();
        var code = await new CliApp(new StringReader(""), output, new StringWriter()).RunAsync(args);
        Assert.That(code, Is.Zero);
        Assert.That(output.ToString(), Does.Contain("Usage:"));
    }

    [TestCase("purchasing", "order", "create", "--vendor", "SUPPLY", "--date", "2026-10-20")]
    [TestCase("purchasing", "order", "show", "not-a-uuid")]
    [TestCase("ap", "invoice", "post", "00000000-0000-0000-0000-000000000001", "--date", "2026-10-20")]
    [TestCase("ap", "invoice", "unpost", "00000000-0000-0000-0000-000000000001")]
    public async Task Missing_retry_ids_and_unsupported_verbs_are_usage_errors(params string[] args)
    {
        var code = await new CliApp(new StringReader(""), new StringWriter(), new StringWriter()).RunAsync(args);
        Assert.That(code, Is.EqualTo(1));
    }
}

[TestFixture]
[NonParallelizable]
public sealed partial class PurchasingCommandPostgresTests
{
    private const string Date = "2026-10-20";
    private string databaseName = null!;
    private string connectionString = null!;
    private NpgsqlConnection admin = null!;
    private DbContext[] contexts = [];
    private GlDbContext Gl => contexts.OfType<GlDbContext>().Single();
    private StockDbContext Stock => contexts.OfType<StockDbContext>().Single();

    [SetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_CLI_TEST_POSTGRES_CONNECTION_STRING") ?? ModuleContexts.DesignTimeConnection);
        settings.Database = "postgres";
        admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        databaseName = "derp_cli_purchasing_" + Guid.NewGuid().ToString("N");
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin)) await command.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        connectionString = settings.ConnectionString;
        contexts = ModuleContexts.CreateAll(connectionString);
        foreach (var context in contexts) await context.Database.MigrateAsync();
        await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
        await Ok("vendor", "create", "--number", "SUPPLY", "--name", "Supplier [one]");
        await Ok("item", "create", "--number", "WIDGET", "--name", "Widget", "--standard-price", "999", "--stocking-unit", "EA");
        await Ok("warehouse", "create", "--code", "MAIN", "--name", "Main stockroom");
        await SetSupplier(0);
        await Ok("terms", "create", "--code", "NET30", "--description", "Net 30", "--kind", "NetDays", "--days", "30");
        var financial = await Ok("purchasing", "financial-settings", "SUPPLY");
        await Ok("purchasing", "set-financial-settings", "SUPPLY", "--term", "NET30", "--credit-limit", "1000000",
            "--version", financial.GetProperty("settings").GetProperty("version").GetString()!);
        foreach (var account in new[] { ("1200", "Inventory", "Asset"), ("2100", "ReceivedNotInvoiced", "Liability"), ("2000", "Payables", "Liability"), ("1000", "Cash", "Asset") })
        {
            await Ok("gl", "account", "create", account.Item1, "--name", account.Item2, "--type", account.Item3);
            await Ok("config", "set", "Purchasing:Accounts:" + account.Item2, "--value", account.Item1);
        }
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
    public async Task Proposal_CLI_refresh_preview_convert_and_history_share_the_domain_boundary()
    {
        await SetSupplier(2);
        await Ok("customer", "create", "--number", "BUYER", "--name", "Customer");
        var order = Id();
        await Ok("sales", "order", "create", "--id", order, "--command-id", Id(), "--customer", "BUYER", "--date", Date);
        await Ok("sales", "order", "add-line", order, "--command-id", Id(), "--item", "WIDGET", "--quantity", "8", "--unit-price", "10");
        var line = (await Ok("sales", "order", "show", order)).GetProperty("lines")[0].GetProperty("id").GetString()!;
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        await Ok("sales", "order", "schedule", order, "--line", line, "--warehouse", "MAIN", "--need-date", "2026-10-23", "--command-id", Id());
        var scope = new[] { "--item", "WIDGET", "--warehouse", "MAIN", "--date", Date };
        await Ok(["planning", "proposals", "preview-refresh", .. scope]);
        string[] refresh = ["planning", "proposals", "refresh", "--command-id", Id(), .. scope];
        await Ok(refresh); await Ok(refresh);
        var rows = await Ok("planning", "proposals", "list", "--item", "WIDGET", "--warehouse", "MAIN");
        Assert.That(rows.GetArrayLength(), Is.EqualTo(1));
        var id = rows[0].GetProperty("id").GetString()!;
        var input = JsonSerializer.Serialize(new[] { new { proposalId = id, version = rows[0].GetProperty("version").GetGuid(), quantity = 8, unitCost = 2.5m } });
        string[] args = ["--command-id", Id(), "--vendor", "SUPPLY", "--order-date", Date, "--file", "-", .. scope];
        var preview = await Run(["planning", "proposals", "preview-convert", .. args], input);
        Assert.That(preview.Code, Is.Zero, preview.Error);
        var converted = await Run(["planning", "proposals", "convert", .. args], input);
        Assert.That(converted.Code, Is.Zero, converted.Error);
        Assert.That((await Run(["planning", "proposals", "convert", .. args], input)).Output, Is.EqualTo(converted.Output));
        var po = JsonDocument.Parse(converted.Output).RootElement.GetProperty("purchaseOrderId").GetString()!;
        Assert.That((await Ok("purchasing", "order", "show", po)).GetProperty("lines")[0].GetProperty("unitCost").GetDecimal(), Is.EqualTo(2.5m));
        var detail = await Ok("planning", "proposals", "show", id);
        Assert.That(detail.GetProperty("allocations").GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok(["planning", "proposals", "preview", .. scope])).GetProperty("calculation").GetProperty("totalShortage").GetDecimal(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Planning_setup_scheduling_and_shortages_use_supported_boundaries()
    {
        await SetSupplier(3);
        await SetSupplier(5);
        var links = await Ok("purchasing", "supplier-item", "list", "--item", "WIDGET");
        Assert.That(links.GetArrayLength(), Is.EqualTo(1));
        Assert.That(links[0].GetProperty("leadTimeDays").GetInt32(), Is.EqualTo(5));
        Assert.That((await Run(["purchasing", "supplier-item", "set", "--vendor", "SUPPLY", "--item", "WIDGET", "--lead-time-days", "-1", "--unit-price", "5", "--vendor-item-number", "SUP-WIDGET", "--version", Guid.Empty.ToString()])).Code, Is.EqualTo(2));
        var (order, line) = await Order(schedule: false);
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        var before = await Ok("purchasing", "order", "show", order);
        await Ok("purchasing", "order", "preview-schedule", order, "--line", line, "--warehouse", "MAIN", "--expected-date", Date, "--actor", "");
        Assert.That((await Ok("purchasing", "order", "show", order)).GetProperty("version").GetGuid(), Is.EqualTo(before.GetProperty("version").GetGuid()));
        var incomplete = await Ok("planning", "shortages", "--item", "WIDGET", "--warehouse", "MAIN", "--date", Date);
        Assert.That(incomplete.GetProperty("isComplete").GetBoolean(), Is.False);
        Assert.That(incomplete.GetProperty("issues")[0].GetProperty("code").GetString(), Is.EqualTo("UnscheduledSupply"));
        var command = Id();
        for (var i = 0; i < 2; i++) await Ok("purchasing", "order", "schedule", order, "--line", line,
            "--warehouse", "MAIN", "--expected-date", Date, "--command-id", command);
        var preview = await Ok("planning", "shortages", "--item", "WIDGET", "--warehouse", "MAIN", "--date", Date);
        Assert.That(preview.GetProperty("isComplete").GetBoolean(), Is.True);
        Assert.That(preview.GetProperty("supply")[1].GetProperty("quantity").GetDecimal(), Is.EqualTo(10));
        var overdue = await Ok("planning", "shortages", "--item", "WIDGET", "--warehouse", "MAIN", "--date", "2026-10-21");
        Assert.That(overdue.GetProperty("issues")[0].GetProperty("code").GetString(), Is.EqualTo("UnavailableIncomingSupply"));
        Assert.That((await Run(["planning", "shortages", "--item", "MISSING", "--warehouse", "MAIN", "--date", Date])).Code, Is.EqualTo(3));
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Complete_split_purchase_to_pay_through_cli_reconciles_stock_and_gl()
    {
        var (order, line) = await Order();
        var actions = await Ok("purchasing", "order", "actions", order);
        Assert.That(actions.GetArrayLength(), Is.EqualTo(7));
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        var receipt = await Receive(order, line, 6);
        var receiptId = receipt.GetProperty("id").GetString()!;
        Assert.That(receipt.GetProperty("total").GetDecimal(), Is.EqualTo(30));
        Assert.That((await Ok("purchasing", "receipt", "show", receiptId)).GetProperty("lines")[0].GetProperty("bins")[0].GetProperty("stockMovementId").GetGuid(), Is.Not.EqualTo(Guid.Empty));
        var rni = await Ok("purchasing", "reconcile-receiving", "--as-of", Date);
        Assert.That(rni.GetProperty("subledger").GetDecimal(), Is.EqualTo(30));
        Assert.That(rni.GetProperty("difference").GetDecimal(), Is.Zero);
        var bill = await Prepare(order, "V-1");
        var invoice = bill.GetProperty("id").GetString()!;
        Assert.That(bill.GetProperty("total").GetDecimal(), Is.EqualTo(30));
        await Ok("ap", "invoice", "validate", invoice, "--date", Date, "--actor", "");
        await Ok("ap", "invoice", "post", invoice, "--date", Date, "--command-id", Id());
        Assert.That((await Ok("purchasing", "received-not-invoiced", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.Zero);
        var payment = await Payment(20);
        await Ok("ap", "payment", "validate", payment, "--date", Date);
        await Ok("ap", "payment", "post", payment, "--date", Date, "--command-id", Id());
        var beforeApplication = await Ok("ap", "vendor", "statement", "supply", "--as-of", Date);
        Assert.That(beforeApplication.GetProperty("invoices")[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(30));
        Assert.That(beforeApplication.GetProperty("payments")[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(20));
        await Ok("ap", "payment", "preview-apply", payment, "--invoice", invoice, "--date", Date, "--amount", "20");
        await Ok("ap", "payment", "apply", payment, "--invoice", invoice, "--date", Date, "--amount", "20", "--id", Id());
        var flow = await Ok("purchasing", "order", "lineage", order);
        Assert.That(flow.GetProperty("receiving").GetString(), Is.EqualTo("PartiallyReceived"));
        Assert.That(flow.GetProperty("settlement").GetString(), Is.EqualTo("PartiallySettled"));
        Assert.That(flow.GetProperty("lines")[0].GetProperty("received").GetDecimal(), Is.EqualTo(6));
        Assert.That((await Ok("ap", "vendor", "statement", "SUPPLY", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.EqualTo(10));
        Assert.That((await Ok("ap", "reconcile", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
        Assert.That((await Run(["purchasing", "order", "close", order, "--command-id", Id()])).Code, Is.EqualTo(2));
        await Receive(order, line, 4);
        var second = (await Prepare(order, "V-2")).GetProperty("id").GetString()!;
        await Ok("ap", "invoice", "post", second, "--date", Date, "--command-id", Id());
        await Ok("purchasing", "order", "close", order, "--command-id", Id()); // Payment is not required for closing.
        var finalPayment = await Payment(30);
        await Ok("ap", "payment", "post", finalPayment, "--date", Date, "--command-id", Id());
        await Ok("ap", "payment", "apply", finalPayment, "--invoice", invoice, "--date", Date, "--amount", "10", "--id", Id());
        await Ok("ap", "payment", "apply", finalPayment, "--invoice", second, "--date", Date, "--amount", "20", "--id", Id());
        Assert.That((await Ok("purchasing", "order", "lineage", order)).GetProperty("settlement").GetString(), Is.EqualTo("Settled"));
        Assert.That((await Ok("ap", "vendor", "statement", "SUPPLY", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.Zero);
        Assert.That((await Ok("ap", "reconcile", "--as-of", Date)).GetProperty("subledger").GetDecimal(), Is.Zero);
        Assert.That((await Ok("purchasing", "reconcile-receiving", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
        Assert.That(await Stock.Movements.SumAsync(m => m.Quantity), Is.EqualTo(10));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(6));
        Assert.That((await Ok("gl", "trial-balance", "--as-of", Date)).GetProperty("totalDebit").GetDecimal(), Is.EqualTo(50));
        Assert.That((await Ok("ap", "invoice", "history", invoice)).GetArrayLength(), Is.GreaterThanOrEqualTo(3));
        var human = await Run(["purchasing", "order", "show", order, "--json", "false"]);
        Assert.That(human.Code, Is.Zero, human.Error);
    }

    [Test]
    public async Task Stable_ids_replay_without_duplicate_movements_journals_or_applications()
    {
        var (order, line) = await Order();
        var submit = Id();
        await Ok("purchasing", "order", "submit", order, "--command-id", submit);
        await Ok("purchasing", "order", "submit", order, "--command-id", submit);
        var receiptId = Id();
        var receipt = await Receive(order, line, 10, receiptId);
        var repeated = await Receive(order, line, 10, receiptId);
        Assert.That(repeated.GetProperty("journalEntryId").GetGuid(), Is.EqualTo(receipt.GetProperty("journalEntryId").GetGuid()));
        Assert.That((await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", receiptId], Receiving(line, 9))).Code, Is.EqualTo(2));
        var invoiceId = Id();
        await Prepare(order, "V-1", invoiceId);
        await Prepare(order, "V-1", invoiceId);
        var post = Id();
        await Ok("ap", "invoice", "post", invoiceId, "--date", Date, "--command-id", post);
        await Ok("ap", "invoice", "post", invoiceId, "--date", Date, "--command-id", post);
        Assert.That((await Run(["ap", "invoice", "post", invoiceId, "--date", Date, "--command-id", Id()])).Code, Is.EqualTo(2));
        var payment = await Payment(50);
        var paymentPost = Id();
        await Ok("ap", "payment", "post", payment, "--date", Date, "--command-id", paymentPost);
        await Ok("ap", "payment", "post", payment, "--date", Date, "--command-id", paymentPost);
        var app = Id();
        for (var i = 0; i < 2; i++) await Ok("ap", "payment", "apply", payment, "--invoice", invoiceId, "--date", Date, "--amount", "50", "--id", app);
        Assert.That(await Stock.Movements.CountAsync(), Is.EqualTo(1));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(3));
        Assert.That((await Run(["purchasing", "order", "submit", order, "--command-id", submit, "--actor", "another-actor"])).Code, Is.EqualTo(2));
    }

    [Test]
    public async Task Previews_and_blocked_commands_keep_decision_evidence_and_do_not_post()
    {
        var (order, line) = await Order();
        var request = new[] { "purchasing", "order", "preview-receive", order, "--date", Date, "--file", "-", "--actor", "" };
        var blocked = await Run(request, Receiving(line, 6));
        Assert.That(blocked.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(blocked.Output).RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        var ready = await Run(request, Receiving(line, 6));
        Assert.That(ready.Code, Is.Zero, ready.Error);
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        var tooMuch = await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", Id()], Receiving(line, 11));
        Assert.That(tooMuch.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(tooMuch.Output).RootElement.GetProperty("evaluation").GetProperty("steps").GetArrayLength(), Is.GreaterThan(0));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        await Receive(order, line, 6);
        var before = await Ok("purchasing", "order", "show", order);
        await Ok("ap", "invoice", "preview-prepare", "--order", order, "--vendor-invoice", "V-1", "--date", Date, "--due", "2026-11-20");
        var after = await Ok("purchasing", "order", "show", order);
        Assert.That(after.GetProperty("version").GetString(), Is.EqualTo(before.GetProperty("version").GetString()));
        Assert.That((await Ok("ap", "invoice", "list")).GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task Vendor_invoice_CLI_captures_actual_charges_and_uses_configured_expense_accounts()
    {
        foreach (var (number, role) in new[] { ("6100", "FreightExpense"), ("6200", "PurchaseTaxExpense") })
        {
            await Ok("gl", "account", "create", number, "--name", role, "--type", "Expense");
            await Ok("config", "set", "Purchasing:Accounts:" + role, "--value", number);
        }
        var (order, line) = await Order();
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        await Receive(order, line, 10);
        await Ok("ap", "invoice", "preview-prepare", "--order", order, "--vendor-invoice", "CHARGES", "--date", Date,
            "--freight", "7.50", "--tax", "4.60");
        var invoice = await Ok("ap", "invoice", "prepare", "--id", Id(), "--order", order, "--vendor-invoice", "CHARGES",
            "--date", Date, "--freight", "7.50", "--tax", "4.60");
        Assert.That(invoice.GetProperty("total").GetDecimal(), Is.EqualTo(62.10m));
        Assert.That(invoice.GetProperty("freightAmount").GetDecimal(), Is.EqualTo(7.50m));
        Assert.That(invoice.GetProperty("taxAmount").GetDecimal(), Is.EqualTo(4.60m));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
        await Ok("ap", "invoice", "post", invoice.GetProperty("id").GetString()!, "--command-id", Id(), "--date", Date);
        Assert.That((await Ok("ap", "reconcile", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
        Assert.That((await Ok("purchasing", "received-not-invoiced", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.Zero);
    }

    [Test]
    public async Task Explicit_matching_and_draft_cancellation_release_reservations()
    {
        var (order, line) = await Order();
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        var receipt = await Receive(order, line, 10);
        var receiptLine = receipt.GetProperty("lines")[0].GetProperty("id").GetString()!;
        var file = JsonSerializer.Serialize(new[] { new { receiptLineId = receiptLine, quantity = 4m } });
        var draft = await Run(["ap", "invoice", "prepare", "--id", Id(), "--order", order, "--vendor-invoice", "V-1", "--date", Date, "--due", "2026-11-20", "--file", "-"], file);
        Assert.That(draft.Code, Is.Zero, draft.Error);
        var bill = JsonDocument.Parse(draft.Output).RootElement;
        Assert.That(bill.GetProperty("total").GetDecimal(), Is.EqualTo(20));
        var invoice = bill.GetProperty("id").GetString()!;
        await Ok("ap", "invoice", "preview-cancel", invoice);
        await Ok("ap", "invoice", "cancel", invoice, "--command-id", Id(), "--reason", "Replace draft");
        Assert.That((await Ok("ap", "invoice", "show", invoice)).GetProperty("status").GetString(), Is.EqualTo("Cancelled"));
        Assert.That((await Prepare(order, "V-1")).GetProperty("total").GetDecimal(), Is.EqualTo(50));
        Assert.That((await Ok("purchasing", "received-not-invoiced", "--as-of", Date)).GetProperty("balance").GetDecimal(), Is.EqualTo(50));
    }

    [Test]
    public async Task Invalid_inputs_missing_documents_and_account_mappings_fail_cleanly()
    {
        Assert.That((await Run(["purchasing", "order", "show", Id()])).Code, Is.EqualTo(3));
        Assert.That((await Run(["ap", "invoice", "show", Id()])).Code, Is.EqualTo(3));
        Assert.That((await Run(["ap", "payment", "show", Id()])).Code, Is.EqualTo(3));
        Assert.That((await Run(["purchasing", "order", "create", "--id", Id(), "--vendor", "SUPPLY", "--date", Date, "--actor", ""])).Code, Is.EqualTo(2));
        Assert.That((await Run(["purchasing", "order", "create", "--id", Guid.Empty.ToString(), "--vendor", "SUPPLY", "--date", Date])).Code, Is.EqualTo(2));
        var (order, line) = await Order();
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        foreach (var invalid in new[] { "[]", "null", "[null]", "[{}]", "[{\"orderLineId\":\"" + line + "\",\"warehouse\":\"MAIN\",\"quantity\":1,\"typo\":2}]" })
            Assert.That((await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", Id()], invalid)).Code, Is.EqualTo(2));
        await Ok("config", "unset", "Purchasing:Accounts:Inventory");
        Assert.That((await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", Id()], Receiving(line, 1))).Code, Is.EqualTo(2));
        var withOverride = await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", Id(), "--inventory-account", "1200"], Receiving(line, 1));
        Assert.That(withOverride.Code, Is.Zero, withOverride.Error);
        Assert.That((await Run(["ap", "reconcile", "--as-of", Date, "--inventory-account", "1000"])).Code, Is.EqualTo(2));
        Assert.That(await Stock.Movements.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Environment_mappings_and_explicit_flags_have_documented_precedence()
    {
        await Ok("config", "set", "Purchasing:Accounts:Inventory", "--environment", "Test", "--value", "missing");
        Assert.That((await Run(["ap", "reconcile", "--as-of", Date, "--environment", "Test"])).Code, Is.EqualTo(3));
        await Ok("ap", "reconcile", "--as-of", Date, "--environment", "Test", "--inventory-account", "1200");
        await Ok("ap", "reconcile", "--as-of", Date, "--environment", "test"); // Case-sensitive scope falls back to global.
        await Ok("config", "set", "Purchasing:Accounts:Inventory", "--environment", "Test", "--value", "");
        Assert.That((await Run(["ap", "reconcile", "--as-of", Date, "--environment", "Test"])).Code, Is.EqualTo(2));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Explicit_empty_matching_duplicate_receiving_and_overapplication_are_not_silently_changed()
    {
        var (order, line) = await Order();
        await Ok("purchasing", "order", "submit", order, "--command-id", Id());
        var duplicate = JsonSerializer.Serialize(new[] { new { orderLineId = line, warehouse = "MAIN", quantity = 1m }, new { orderLineId = line, warehouse = "main", quantity = 1m } });
        Assert.That((await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", Id()], duplicate)).Code, Is.EqualTo(2));
        Assert.That(await Stock.Movements.CountAsync(), Is.Zero);
        await Receive(order, line, 10);
        Assert.That((await Run(["ap", "invoice", "prepare", "--id", Id(), "--order", order, "--vendor-invoice", "V-1", "--date", Date, "--due", "2026-11-20", "--file", "-"], "[]")).Code, Is.EqualTo(2));
        var bill = (await Prepare(order, "V-1")).GetProperty("id").GetString()!;
        await Ok("ap", "invoice", "post", bill, "--date", Date, "--command-id", Id());
        var payment = await Payment(20);
        await Ok("ap", "payment", "post", payment, "--date", Date, "--command-id", Id());
        Assert.That((await Run(["ap", "payment", "apply", payment, "--invoice", bill, "--date", Date, "--amount", "21", "--id", Id()])).Code, Is.EqualTo(2));
        Assert.That((await Ok("ap", "vendor", "statement", "SUPPLY", "--as-of", Date)).GetProperty("payments")[0].GetProperty("remaining").GetDecimal(), Is.EqualTo(20));
    }

    [Test]
    public async Task Rejection_revision_cancellation_and_paging_are_exposed()
    {
        var id = Id();
        await Ok("purchasing", "order", "create", "--id", id, "--vendor", "SUPPLY", "--date", Date);
        var rejected = await Run(["purchasing", "order", "submit", id, "--command-id", Id()]);
        Assert.That(rejected.Code, Is.EqualTo(2));
        Assert.That(JsonDocument.Parse(rejected.Output).RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
        await Ok("purchasing", "order", "add-line", id, "--command-id", Id(), "--item", "WIDGET", "--quantity", "1", "--unit-cost", "5");
        var pending = await Run(["purchasing", "order", "submit", id, "--command-id", Id()]);
        Assert.That(pending.Code, Is.Zero);
        var submission = JsonDocument.Parse(pending.Output).RootElement;
        Assert.That((await Ok("purchasing", "order", "show", id)).GetProperty("status").GetString(), Is.EqualTo("PendingApproval"));
        await Ok("purchasing", "order", "return", id, "--command-id", Id(), "--version", submission.GetProperty("orderVersion").GetString()!,
            "--submission", submission.GetProperty("id").GetString()!, "--reason", "Correct draft");
        await Ok("purchasing", "order", "revise", id, "--command-id", Id());
        await Ok("purchasing", "order", "cancel", id, "--command-id", Id(), "--reason", "No longer required");
        Assert.That((await Ok("purchasing", "order", "list", "--status", "Cancelled", "--limit", "1")).GetArrayLength(), Is.EqualTo(1));
        Assert.That((await Ok("purchasing", "order", "list", "--offset", "1")).GetArrayLength(), Is.Zero);
        Assert.That((await Run(["ap", "invoice", "list", "--limit", "0"])).Code, Is.EqualTo(2));
    }

    private async Task SetSupplier(int days)
    {
        var links = await Ok("purchasing", "supplier-item", "list", "--item", "WIDGET");
        var version = links.GetArrayLength() == 0 ? Guid.Empty.ToString() : links[0].GetProperty("version").GetString()!;
        await Ok("purchasing", "supplier-item", "set", "--vendor", "supply", "--item", "widget",
            "--lead-time-days", days.ToString(), "--unit-price", "5", "--vendor-item-number", "SUP-WIDGET", "--version", version);
    }

    private async Task<(string Order, string Line)> Order(bool schedule = true)
    {
        var id = Id();
        await Ok("purchasing", "order", "create", "--id", id, "--vendor", "supply", "--date", Date);
        await Ok("purchasing", "order", "add-line", id, "--command-id", Id(), "--item", "widget", "--quantity", "10", "--unit-cost", "5");
        var order = await Ok("purchasing", "order", "show", id);
        var line = order.GetProperty("lines")[0].GetProperty("id").GetString()!;
        if (schedule) await Ok("purchasing", "order", "schedule", id, "--line", line, "--warehouse", "MAIN", "--expected-date", Date, "--command-id", Id());
        return (id, line);
    }
    private static string Receiving(string line, decimal quantity) => JsonSerializer.Serialize(new[] { new { orderLineId = line, warehouse = "main", quantity } });
    private async Task<JsonElement> Receive(string order, string line, decimal quantity, string? id = null)
    {
        var result = await Run(["purchasing", "order", "receive", order, "--date", Date, "--file", "-", "--id", id ?? Id()], Receiving(line, quantity));
        Assert.That(result.Code, Is.Zero, result.Error + result.Output);
        return JsonDocument.Parse(result.Output).RootElement.Clone();
    }
    private Task<JsonElement> Prepare(string order, string number, string? id = null) => Ok("ap", "invoice", "prepare", "--id", id ?? Id(), "--order", order,
        "--vendor-invoice", number, "--date", Date, "--due", "2026-11-20");
    private async Task<string> Payment(decimal amount) => (await Ok("ap", "payment", "create", "--id", Id(), "--vendor", "SUPPLY", "--date", Date,
        "--amount", amount.ToString(System.Globalization.CultureInfo.InvariantCulture), "--reference", "Bank transfer")).GetProperty("id").GetString()!;
    private static string Id() => Guid.NewGuid().ToString();
    private async Task<JsonElement> Ok(params string[] args)
    {
        var result = await Run(args);
        Assert.That(result.Code, Is.Zero, result.Error + result.Output);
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
        if (!args.Contains("--actor")) options.AddRange(["--actor", "cli-purchasing-test"]);
        options.AddRange(args);
        var code = await new CliApp(new StringReader(stdin), output, error).RunAsync(options.ToArray());
        return (code, output.ToString(), error.ToString());
    }
}
