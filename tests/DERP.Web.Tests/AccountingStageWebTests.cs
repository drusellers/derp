using System.Net;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Standalone_cash_stages_preserve_draft_identity_and_failed_posting_inputs(bool purchasing)
    {
        var number = "STAGE-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", number, "Stage test partner");
        var register = purchasing ? "/procure-to-pay/payments" : "/order-to-cash/receipts";
        var create = await Get(register + "/new");
        AccountingStageTests.AssertStage(create, 1);
        var id = Hidden(create, "Input.Id");
        using (var saved = await Post(register + "/new", new()
        {
            ["Input.Id"] = id, ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15",
            ["Input.Amount"] = "25", ["Input.Reference"] = "External bank settlement"
        })) Assert.That(await AssertRedirect(saved), Is.EqualTo(register + "/" + id));
        var path = register + "/" + id;
        var html = await Get(path);
        AccountingStageTests.AssertStage(html, 2);
        await AssertDraftHasNoJournal(purchasing, false, Guid.Parse(id));
        var command = Hidden(html, "CommandId", required: purchasing);
        using (var failed = await Post(path, new() { ["CommandId"] = command, ["Date"] = "invalid-date" }))
        {
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var retry = await failed.Content.ReadAsStringAsync();
            AccountingStageTests.AssertStage(retry, 2);
            Assert.That(Hidden(retry, "CommandId", required: purchasing), Is.EqualTo(command));
            Assert.That(Hidden(retry, "Date"), Is.EqualTo("invalid-date"));
        }
        await AssertDraftHasNoJournal(purchasing, false, Guid.Parse(id));
        using (var posted = await Post(path, new() { ["CommandId"] = command, ["Date"] = "2026-01-15" }))
            Assert.That(await AssertRedirect(posted), Is.EqualTo(path));
        Assert.That(await Get(path), Does.Not.Contain("class=\"accounting-stage\""));
    }

    private async Task AssertDraftHasNoJournal(bool purchasing, bool invoice, Guid id)
    {
        if (purchasing)
        {
            await using var db = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
            var journal = invoice
                ? await db.Invoices.Where(row => row.Id == id && row.Status == DERP.Payables.DocumentStatus.Draft).Select(row => row.JournalEntryId).SingleAsync()
                : await db.Payments.Where(row => row.Id == id && row.Status == DERP.Payables.DocumentStatus.Draft).Select(row => row.JournalEntryId).SingleAsync();
            Assert.That(journal, Is.Null);
        }
        else
        {
            await using var db = new DERP.Receivables.ReceivablesDbContext(ModuleContexts.Options<DERP.Receivables.ReceivablesDbContext>("receivables", connectionString));
            var journal = invoice
                ? await db.Invoices.Where(row => row.Id == id && row.Status == DERP.Receivables.DocumentStatus.Draft).Select(row => row.JournalEntryId).SingleAsync()
                : await db.Receipts.Where(row => row.Id == id && row.Status == DERP.Receivables.DocumentStatus.Draft).Select(row => row.JournalEntryId).SingleAsync();
            Assert.That(journal, Is.Null);
        }
    }
}
