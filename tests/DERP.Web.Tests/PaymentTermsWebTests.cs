using System.Net;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.PaymentTerms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Payment_terms_setup_is_audited_immutable_and_replay_safe()
    {
        const string page = "/settings/payment-terms";
        var html = await Get(page);
        Assert.That(html, Does.Contain("PREPAY").And.Contain("Create payment term").And.Contain("Definitions are permanent"));
        var code = "WEBNET-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var id = Hidden(html, "Input.Id");
        var values = new Dictionary<string, string>
        {
            ["Input.Id"] = id, ["Input.Code"] = code.ToLowerInvariant(), ["Input.Description"] = "Net 12 days",
            ["Input.Kind"] = "NetDays", ["Input.Days"] = "12"
        };
        using (var noToken = await client.PostAsync(page, new FormUrlEncodedContent(values)))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(page, values)) await AssertRedirect(saved);
        using (var replay = await Post(page, values)) await AssertRedirect(replay);
        html = await Get(page);
        Assert.That(html, Does.Contain(code).And.Contain("Due 12 calendar days after invoice date"));
        await using var db = new PaymentTermsDbContext(new DbContextOptionsBuilder<PaymentTermsDbContext>().UseNpgsql(connectionString).Options);
        var term = await db.Terms.AsNoTracking().SingleAsync(t => t.Id == Guid.Parse(id));
        Assert.That(term.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(term.Days, Is.EqualTo(12));
        Assert.That(await db.Terms.CountAsync(t => t.Code == code), Is.EqualTo(1));
        using (var changedReplay = await Post(page, new(values) { ["Input.Days"] = "13" }))
            Assert.That(await changedReplay.Content.ReadAsStringAsync(), Does.Contain("already created a different definition"));
        using (var duplicate = await Post(page, new(values) { ["Input.Id"] = Guid.NewGuid().ToString() }))
        {
            var retry = await duplicate.Content.ReadAsStringAsync();
            Assert.That(retry, Does.Contain("payment-term code already exists"));
            Assert.That(Hidden(retry, "Input.Code"), Is.EqualTo(code.ToLowerInvariant()));
        }
        // Published definitions cannot be edited or deleted through normal persistence either.
        var tracked = await db.Terms.SingleAsync(t => t.Id == Guid.Parse(id));
        db.Entry(tracked).Property(t => t.Description).CurrentValue = "Changed";
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [TestCase("BAD CODE", "NetDays", "30")]
    [TestCase("BAD", "NetDays", "3651")]
    [TestCase("BAD", "Prepay", "1")]
    [TestCase("BAD", "99", "0")]
    [TestCase("BAD", "NetDays", "not-days")]
    public async Task Payment_terms_setup_retains_invalid_input_without_writing(string code, string kind, string days)
    {
        var id = Guid.NewGuid();
        using var invalid = await Post("/settings/payment-terms", new()
        {
            ["Input.Id"] = id.ToString(), ["Input.Code"] = code, ["Input.Description"] = "Retain this description",
            ["Input.Kind"] = kind, ["Input.Days"] = days
        });
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await invalid.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("validation-summary-errors").And.Contain("Retain this description"));
        Assert.That(Hidden(html, "Input.Id"), Is.EqualTo(id.ToString()));
        Assert.That(Hidden(html, "Input.Days"), Is.EqualTo(days));
        await using var db = new PaymentTermsDbContext(new DbContextOptionsBuilder<PaymentTermsDbContext>().UseNpgsql(connectionString).Options);
        Assert.That(await db.Terms.AnyAsync(t => t.Id == id), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Invoice_term_overrides_are_dropdowns_with_captured_default_and_retained_failed_selection(bool purchasing)
    {
        var number = "TERMS-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", number, "Term selection partner");
        await Master("items", number, "Term selection item");
        if (purchasing) await Supplier(number, number, "5");
        var root = purchasing ? "/procure-to-pay" : "/order-to-cash";
        var order = await Create(root + "/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(order, "AddLine", new() { ["Input.ItemNumber"] = number });
        var html = await Get(order + "?operation=PrepareInvoice");
        var selector = Regex.Match(html, "<select[^>]*name=\"Input.PaymentTermCode\"[\\s\\S]*?</select>").Value;
        Assert.That(selector, Does.Contain("Use order terms (PREPAY)").And.Contain("value=\"PREPAY\"").And.Contain("aria-describedby=\"payment-term-override-help\""));
        Assert.That(html, Does.Not.Match("<input[^>]*name=\"Input.PaymentTermCode\""));
        var managementLink = Regex.Match(html, "<a(?=[^>]*href=\"/settings/payment-terms\")(?=[^>]*target=\"_blank\")[^>]*>").Value;
        Assert.That(managementLink, Does.Contain("rel=\"noopener\""));
        if (purchasing)
            Assert.That(html, Does.Contain("number printed on the vendor’s bill").And.Contain("name=\"Input.VendorInvoiceNumber\""));
        using var invalid = await Post(order, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "PrepareInvoice",
            ["Input.PaymentTermCode"] = "PREPAY", ["Input.Date"] = "bad-date", ["Input.VendorInvoiceNumber"] = "SUP-1042"
        });
        var retry = await invalid.Content.ReadAsStringAsync();
        Assert.That(retry, Does.Contain("selected=\"selected\" value=\"PREPAY\""));
        if (purchasing) Assert.That(Hidden(retry, "Input.VendorInvoiceNumber"), Is.EqualTo("SUP-1042"));
    }

    [TestCase("ReadPaymentTerms")]
    [TestCase("CreatePaymentTerm")]
    public async Task Payment_term_permissions_are_independent_and_denied_writes_do_not_persist(string deniedOperation)
    {
        await using var restricted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IOperationAuthorizer>(new DenyTermOperation(deniedOperation))));
        using var restrictedClient = restricted.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (deniedOperation == "ReadPaymentTerms")
        {
            using var denied = await restrictedClient.GetAsync("/settings/payment-terms");
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            return;
        }
        var previous = client;
        client = restrictedClient;
        try
        {
            using var denied = await Post("/settings/payment-terms", new()
            {
                ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Code"] = "DENIED", ["Input.Description"] = "Denied term",
                ["Input.Kind"] = "NetDays", ["Input.Days"] = "1"
            });
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
        finally { client = previous; }
        await using var db = new PaymentTermsDbContext(new DbContextOptionsBuilder<PaymentTermsDbContext>().UseNpgsql(connectionString).Options);
        Assert.That(await db.Terms.AnyAsync(t => t.Code == "DENIED"), Is.False);
    }
    private sealed class DenyTermOperation(string operation) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string name, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(name != operation);
    }
}
