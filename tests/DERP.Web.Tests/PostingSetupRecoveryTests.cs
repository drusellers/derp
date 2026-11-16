using System.Net;
using System.Text.RegularExpressions;
using DERP.Migrations;
using DERP.Receivables;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(true, "")]
    [TestCase(true, "MISSING-ACCOUNT")]
    [TestCase(false, "")]
    public async Task Sales_posting_errors_link_to_account_settings_without_posting(bool invoice, string account)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customer = "RECOVERY-C-" + suffix;
        await Master("customers", customer, "Posting recovery customer");
        string path;
        if (invoice)
        {
            var item = "RECOVERY-I-" + suffix;
            await Master("items", item, "Posting recovery item");
            var order = await Create("/order-to-cash/orders/new", new()
            {
                ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15",
            });
            await OrderAction(order, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
            await OrderAction(order, "Submit");
            path = await OrderAction(order, "PrepareInvoice");
        }
        else
            path = await Create("/order-to-cash/receipts/new", new()
            {
                ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15",
                ["Input.Amount"] = "10", ["Input.Reference"] = "Recovery test",
            });

        await using var unconfigured = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString,
            ["Sales:Accounts:Receivables"] = account, ["Sales:Accounts:Revenue"] = "4000", ["Sales:Accounts:Cash"] = "1000",
        });
        var previous = client;
        using var recoveryClient = unconfigured.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client = recoveryClient;
        try
        {
            var command = Guid.NewGuid().ToString();
            var input = invoice
                ? new Dictionary<string, string> { ["Input.CommandId"] = command, ["Input.Action"] = "Post", ["Input.Date"] = "2026-01-15" }
                : new Dictionary<string, string> { ["CommandId"] = command, ["Date"] = "2026-01-15" };
            using var blocked = await Post(path, input);
            var html = await blocked.Content.ReadAsStringAsync();
            var alert = Regex.Match(html, """<div class="validation-summary-errors" role="alert">.*?</div>""", RegexOptions.Singleline).Value;
            Assert.That(alert, Does.Contain("Sales:Accounts:Receivables").And.Contain("Configure sales posting accounts"));
            Assert.That(alert, Does.Contain("save the settings"));
            var link = WebUtility.HtmlDecode(Regex.Match(alert, """href="([^"]+)"[^>]*>Configure sales posting accounts""").Groups[1].Value);
            Assert.That(link, Is.EqualTo("/settings/sales-posting"));
            var setup = await Get(link);
            Assert.That(setup, Does.Contain("Input.Receivables").And.Contain("Input.Cash").And.Contain("Save posting accounts"));
            if (invoice) Assert.That(html, Does.Contain(command));
            else Assert.That(html, Does.Contain("2026-01-15").And.Not.Contain("name=\"CommandId\""));
            AccountingStageTests.AssertStage(html, 2);
        }
        finally { client = previous; }

        await using var db = new ReceivablesDbContext(ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString));
        var id = Guid.Parse(path.Split('/').Last());
        if (invoice)
        {
            var document = await db.Invoices.SingleAsync(row => row.Id == id);
            Assert.That(document.Status, Is.EqualTo(DocumentStatus.Draft));
            Assert.That(document.JournalEntryId, Is.Null);
        }
        else
        {
            var document = await db.Receipts.SingleAsync(row => row.Id == id);
            Assert.That(document.Status, Is.EqualTo(DocumentStatus.Draft));
            Assert.That(document.JournalEntryId, Is.Null);
        }
    }
}
