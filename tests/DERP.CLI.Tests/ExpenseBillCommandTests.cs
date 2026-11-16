using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI.Tests;

public sealed partial class PurchasingCommandPostgresTests
{
    [Test]
    public async Task CLI_expense_bills_create_from_stdin_post_with_AP_only_and_share_payment_settlement()
    {
        await Ok("gl", "account", "create", "6000", "--name", "Internet expense", "--type", "Expense");
        await Ok("config", "set", "Purchasing:Accounts:Inventory", "--value", "");
        await Ok("config", "set", "Purchasing:Accounts:ReceivedNotInvoiced", "--value", "");
        var id = Id();
        var args = new[] { "ap", "invoice", "create", "--id", id, "--vendor", "SUPPLY", "--vendor-invoice", "INTERNET-001",
            "--date", Date, "--file", "-" };
        const string lines = """[{"accountNumber":"6000","description":"Internet","amount":100},{"accountNumber":"6000","description":"Support","amount":30}]""";
        var created = await Run(args, lines);
        Assert.That(created.Code, Is.Zero, created.Error + created.Output);
        using var json = JsonDocument.Parse(created.Output);
        Assert.That(json.RootElement.GetProperty("kind").GetString(), Is.EqualTo("ExpenseBill"));
        Assert.That(json.RootElement.GetProperty("total").GetDecimal(), Is.EqualTo(130));
        Assert.That(json.RootElement.GetProperty("purchaseOrderId").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        var replay = await Run(args, lines);
        Assert.That(replay.Code, Is.Zero, replay.Error);
        Assert.That(JsonDocument.Parse(replay.Output).RootElement.GetProperty("version").GetString(), Is.EqualTo(json.RootElement.GetProperty("version").GetString()));
        await Ok("ap", "invoice", "validate", id, "--date", Date);
        var command = Id();
        var post = await Ok("ap", "invoice", "post", id, "--date", Date, "--command-id", command,
            "--version", json.RootElement.GetProperty("version").GetString()!);
        Assert.That(post.GetProperty("status").GetString(), Is.EqualTo("Posted"));
        var repeated = await Ok("ap", "invoice", "post", id, "--date", Date, "--command-id", command,
            "--version", json.RootElement.GetProperty("version").GetString()!);
        Assert.That(repeated.GetProperty("journalEntryId").GetString(), Is.EqualTo(post.GetProperty("journalEntryId").GetString()));
        var shown = await Ok("ap", "invoice", "show", id);
        Assert.That(shown.GetProperty("expenseLines").GetArrayLength(), Is.EqualTo(2));
        var pay = await Payment(30);
        await Ok("ap", "payment", "post", pay, "--date", Date, "--command-id", Id());
        await Ok("ap", "payment", "apply", pay, "--invoice", id, "--date", Date, "--amount", "30", "--id", Id());
        var statement = await Ok("ap", "vendor", "statement", "SUPPLY", "--as-of", Date);
        Assert.That(statement.GetProperty("balance").GetDecimal(), Is.EqualTo(100));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(2));
        var listed = await Ok("ap", "invoice", "list");
        Assert.That(listed.EnumerateArray().Single().GetProperty("kind").GetString(), Is.EqualTo("ExpenseBill"));
    }

    [Test]
    public async Task CLI_expense_bill_file_rejects_asset_coding_and_precision_without_any_invoice()
    {
        await Ok("gl", "account", "create", "6000", "--name", "Internet expense", "--type", "Expense");
        foreach (var lines in new[] {
            """[{"accountNumber":null,"description":"Invalid account","amount":1}]""",
            """[{"accountNumber":"6000","description":"Excess precision","amount":0.001}]""",
            """[{"accountNumber":"1000","description":"Not an expense","amount":100}]""",
            """[{"accountNumber":"MISSING","description":"Missing account","amount":100}]""",
            """[]""" })
        {
            var result = await Run(["ap", "invoice", "create", "--id", Id(), "--vendor", "SUPPLY",
                "--vendor-invoice", "BAD", "--date", Date, "--file", "-"], lines);
            Assert.That(result.Code, Is.Not.Zero);
        }
        Assert.That(await contexts.OfType<DERP.Payables.PayablesDbContext>().Single().Invoices.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
    }
}
