using System.Net;
using DERP.Abstractions;
using DERP.GL;
using DERP.Migrations;
using DERP.Receivables;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class ResourceAccess(string verb, Guid? deniedId = null) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != verb || deniedId is { } denied && id != denied);
    }

    private async Task<string> CashDraft(bool purchasing)
    {
        var number = "CASH-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", number, "Cash workflow partner");
        return await Create(purchasing ? "/procure-to-pay/payments/new" : "/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15",
            ["Input.Amount"] = "10", ["Input.Reference"] = "Private settled cash"
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Cash_posting_teaches_effects_and_same_request_retries_create_one_journal(bool purchasing)
    {
        var path = await CashDraft(purchasing);
        var html = await Get(path);
        Assert.That(html, Does.Contain("What this does").And.Contain("After this action succeeds").And.Contain("explicitly applied"));
        if (!purchasing) Assert.That(html, Does.Not.Contain("name=\"CommandId\"").And.Contain("same date returns the existing posting"));
        var command = Guid.NewGuid().ToString();
        for (var i = 0; i < 2; i++)
            using (var response = await Post(path, new() { ["CommandId"] = command, ["Date"] = "2026-01-15" }))
                await AssertRedirect(response);
        var id = Guid.Parse(path.Split('/').Last());
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        Assert.That(await gl.JournalEntries.CountAsync(j => j.SourceDocumentId == id.ToString()), Is.EqualTo(1));
        if (!purchasing)
        {
            using var mismatch = await Post(path, new() { ["Date"] = "2026-01-16" });
            Assert.That(await mismatch.Content.ReadAsStringAsync(), Does.Contain("another accounting date"));
            Assert.That(await gl.JournalEntries.CountAsync(j => j.SourceDocumentId == id.ToString()), Is.EqualTo(1));
        }
        Assert.That(await Get(path), Does.Contain("Posted cash is not invoice settlement").And.Contain("funding assignment"));
    }

    [TestCase("ReadReceipt", false)]
    [TestCase("ReadReceipt", true)]
    [TestCase("PostReceipt", true)]
    public async Task Receipt_denial_protects_GET_POST_redisplay_and_paged_reads(string permission, bool resourceSpecific)
    {
        var path = await CashDraft(false);
        var id = Guid.Parse(path.Split('/').Last());
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess(permission, resourceSpecific ? id : null));
        }));
        using var denied = deniedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var detail = await denied.GetAsync(path);
        Assert.That(detail.StatusCode, Is.EqualTo(permission == "ReadReceipt" ? HttpStatusCode.Forbidden : HttpStatusCode.OK));
        if (permission == "ReadReceipt")
        {
            Assert.That(await detail.Content.ReadAsStringAsync(), Does.Not.Contain("Private settled cash"));
            using var list = await denied.GetAsync("/order-to-cash/receipts");
            Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await list.Content.ReadAsStringAsync(), Does.Not.Contain("Private settled cash"));
        }
        var token = Hidden(await denied.GetStringAsync("/finance/journals/new"), "__RequestVerificationToken");
        foreach (var date in permission == "ReadReceipt" ? new[] { "invalid-date", "2026-01-15" } : new[] { "2026-01-15" })
        {
            using var post = await denied.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = token, ["Date"] = date }));
            Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await post.Content.ReadAsStringAsync(), Does.Not.Contain("Private settled cash"));
        }
        await AssertDraftHasNoJournal(false, false, id);
    }

    [Test]
    public async Task Receipt_application_disclosure_requires_independent_invoice_read_permission()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customer = "APP-C-" + suffix;
        var item = "APP-I-" + suffix;
        await Master("customers", customer, "Application customer");
        await Master("items", item, "Application item");
        var order = await Create("/order-to-cash/orders/new", new()
        { ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15" });
        await OrderAction(order, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(order, "Submit");
        var invoice = await OrderAction(order, "PrepareInvoice");
        await InvoiceAction(invoice, "Post");
        var receipt = await Create("/order-to-cash/receipts/new", new()
        { ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Protected application" });
        using (var posted = await Post(receipt, new() { ["Date"] = "2026-01-15" })) await AssertRedirect(posted);
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = await FundNumber(receipt), ["Input.Amount"] = "5" });
        var invoiceId = Guid.Parse(invoice.Split('/').Last());
        await using var invoices = new ReceivablesDbContext(ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString));
        var invoiceNumber = (await invoices.Invoices.SingleAsync(i => i.Id == invoiceId)).Number;
        Assert.That(await Get(receipt), Does.Contain("Invoice " + invoiceNumber).And.Contain(invoice));
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new ResourceAccess("ReadInvoice", invoiceId));
        }));
        using var denied = deniedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var get = await denied.GetAsync(receipt);
        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await get.Content.ReadAsStringAsync(), Does.Contain("Invoice unavailable (missing or access denied).")
            .And.Not.Contain(invoiceId.ToString()).And.Not.Contain("Invoice " + invoiceNumber));
        var token = Hidden(await denied.GetStringAsync("/finance/journals/new"), "__RequestVerificationToken");
        using var post = await denied.PostAsync(receipt, new FormUrlEncodedContent(new Dictionary<string, string>
        { ["__RequestVerificationToken"] = token, ["Date"] = "invalid-date" }));
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await post.Content.ReadAsStringAsync(), Does.Contain("Invoice unavailable (missing or access denied).")
            .And.Not.Contain(invoiceId.ToString()).And.Not.Contain("Invoice " + invoiceNumber));
    }

    [Test]
    public async Task Payment_blocked_date_has_actionable_feedback_and_preserves_command_and_date()
    {
        var path = await CashDraft(true);
        var command = Guid.NewGuid().ToString();
        using var response = await Post(path, new() { ["CommandId"] = command, ["Date"] = "2026-01-14" });
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Payment posting is blocked").And.Contain("on or after the payment date").And.Contain("Decision details"));
        Assert.That(Hidden(html, "CommandId"), Is.EqualTo(command));
        Assert.That(Hidden(html, "Date"), Is.EqualTo("2026-01-14"));
        await AssertDraftHasNoJournal(true, false, Guid.Parse(path.Split('/').Last()));
    }
}
