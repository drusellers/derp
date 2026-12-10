using System.Net;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.Migrations;
using DERP.Receivables;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static string CustomerTermsForm(string html) => Regex.Match(html,
        """<form(?=[^>]*class="editor customer-terms-form")[\s\S]*?</form>""").Value;

    [Test]
    public async Task Customer_terms_tab_saves_through_financial_settings_without_changing_other_forms()
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Terms tab customer"));
        var id = Guid.Parse(CustomerTabPath(path).Split('/').Last());
        var code = "TAB-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        using (var definition = await Post("/settings/payment-terms", new()
        {
            ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Code"] = code, ["Input.Description"] = "Net 14 days",
            ["Input.Kind"] = "NetDays", ["Input.Days"] = "14"
        })) await AssertRedirect(definition);
        var html = await Get(path);
        Assert.That(html, Does.Contain("data-tab=\"terms\"").And.Contain("Terms and credit"));
        Assert.That(html, Does.Not.Contain("customer-setup-title").And.Not.Contain(path + "/financial-settings"));
        var form = CustomerTermsForm(html);
        Assert.That(form, Does.Contain("__RequestVerificationToken").And.Contain("PREPAY").And.Contain(code));
        var values = new Dictionary<string, string>
        {
            ["TermsInput.TermCode"] = code, ["TermsInput.CreditLimit"] = "1234.56",
            ["TermsInput.Version"] = Hidden(form, "TermsInput.Version"),
            ["Input.Name"] = "Do not rename", ["Address.Id"] = "not-a-uuid"
        };
        using (var noToken = await client.PostAsync(InlineAddressAction(form), new FormUrlEncodedContent(values)))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var saved = await Post(InlineAddressAction(form), values);
        Assert.That(await AssertRedirect(saved), Is.EqualTo(path + "#customer-terms"));
        await using var ar = new ReceivablesDbContext(ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString));
        var settings = await ar.FinancialSettings.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.That(settings.CreditLimit, Is.EqualTo(1234.56m));
        Assert.That((await ar.Set<DERP.PaymentTerms.PaymentTerm>().SingleAsync(t => t.Id == settings.DefaultTermId)).Code, Is.EqualTo(code));
        Assert.That(settings.ModifiedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        Assert.That((await db.Customers.SingleAsync(c => c.Id == id)).Name, Is.EqualTo("Terms tab customer"));
        Assert.That(await db.BillTos.AnyAsync(a => a.CustomerId == id), Is.False);
        Assert.That(await db.ShipTos.AnyAsync(a => a.CustomerId == id), Is.False);
        var returned = await Get(path);
        Assert.That(Hidden(returned, "TermsInput.CreditLimit"), Is.EqualTo("1234.56"));
        Assert.That(returned, Does.Contain("Existing order and invoice terms are retained").And.Contain("Zero does not mean unlimited"));
    }

    [TestCase("PREPAY", "-1")]
    [TestCase("PREPAY", "0.001")]
    [TestCase("PREPAY", "not-a-number")]
    [TestCase("", "5")]
    [TestCase("NOT-DEFINED", "5")]
    public async Task Customer_terms_tab_validation_reopens_the_tab_and_retains_inputs(string code, string limit)
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Terms validation customer"));
        var form = CustomerTermsForm(await Get(path));
        using var response = await Post(InlineAddressAction(form), new()
        {
            ["TermsInput.TermCode"] = code, ["TermsInput.CreditLimit"] = limit,
            ["TermsInput.Version"] = Hidden(form, "TermsInput.Version")
        });
        var returned = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(returned, Does.Contain("validation-summary-errors").And.Contain("data-active-tab=\"terms\"").And.Contain("data-save-attempt=\"true\""));
        Assert.That(Hidden(returned, "TermsInput.CreditLimit"), Is.EqualTo(limit));
        Assert.That(returned, Does.Not.Contain("<li>The Name field is required"));
        if (code.Length > 0) Assert.That(CustomerTermsForm(returned), Does.Contain("value=\"" + code + "\""));
        Assert.That(InlineAddressForms(returned), Has.Length.EqualTo(2));
    }

    [Test]
    public async Task Customer_terms_tab_rejects_stale_settings_and_preserves_the_submitted_version()
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Stale terms customer"));
        var form = CustomerTermsForm(await Get(path));
        var version = Hidden(form, "TermsInput.Version");
        var values = new Dictionary<string, string>
        {
            ["TermsInput.TermCode"] = "PREPAY", ["TermsInput.CreditLimit"] = "10", ["TermsInput.Version"] = version
        };
        using (var changed = await Post(InlineAddressAction(form), values)) await AssertRedirect(changed);
        values["TermsInput.CreditLimit"] = "20";
        using var stale = await Post(InlineAddressAction(form), values);
        var returned = await stale.Content.ReadAsStringAsync();
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(returned, Does.Contain("Reload the page before saving").And.Contain("data-active-tab=\"terms\""));
        Assert.That(Hidden(returned, "TermsInput.CreditLimit"), Is.EqualTo("20"));
        Assert.That(Hidden(returned, "TermsInput.Version"), Is.EqualTo(version));
        await using var ar = new ReceivablesDbContext(ModuleContexts.Options<ReceivablesDbContext>("receivables", connectionString));
        Assert.That((await ar.FinancialSettings.SingleAsync(s => s.Id == Guid.Parse(CustomerTabPath(path).Split('/').Last()))).CreditLimit, Is.EqualTo(10));
    }
}
