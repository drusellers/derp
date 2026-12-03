using System.Net;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static string CustomerTabPath(string target) => "/master-data/customers/"
        + Regex.Match(target, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value;
    private static string CustomerMaintenancePath(string target) => CustomerTabPath(target) + "/edit";
    private static string[] InlineAddressForms(string html) => Regex.Matches(html,
        """<form(?=[^>]*class="editor customer-address-form")[\s\S]*?</form>""").Select(m => m.Value).ToArray();
    private static Dictionary<string, string> InlineAddress(string id, string city = "Austin", string version = "") => new()
    {
        ["Address.Id"] = id, ["Address.Version"] = version, ["Address.Code"] = "MAIN",
        ["Address.Name"] = "Recipient", ["Address.Line1"] = "1 Main St", ["Address.City"] = city,
        ["Address.Region"] = "TX", ["Address.PostalCode"] = "78701", ["Address.CountryCode"] = "US",
        ["Address.IsActive"] = "true"
    };
    private static string InlineAddressAction(string form) => WebUtility.HtmlDecode(Regex.Match(form, "action=\"([^\"]+)\"").Groups[1].Value);

    [Test]
    public async Task Customer_tabs_create_edit_and_deactivate_addresses_on_the_customer_page()
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Tabbed customer"));
        var customerId = Guid.Parse(CustomerTabPath(path).Split('/').Last());
        var html = await Get(path);
        Assert.That(html, Does.Contain("data-tab=\"details\"").And.Contain("data-tab=\"bill-to\"").And.Contain("data-tab=\"ship-to\""));
        Assert.That(html, Does.Not.Contain(path + "/addresses"));
        var forms = InlineAddressForms(html);
        Assert.That(forms, Has.Length.EqualTo(2));
        foreach (var form in forms)
        {
            Assert.That(form, Does.Contain("__RequestVerificationToken"));
            var action = InlineAddressAction(form);
            using var response = await Post(action, InlineAddress(Hidden(form, "Address.Id")));
            var target = await AssertRedirect(response);
            Assert.That(target, Does.StartWith(path + "#customer-"));
        }
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var bill = await db.BillTos.SingleAsync(a => a.CustomerId == customerId);
        var ship = await db.ShipTos.SingleAsync(a => a.CustomerId == customerId);
        Assert.That(ship.Id, Is.Not.EqualTo(bill.Id));
        var edited = InlineAddressForms(await Get(path)).Single(f => Hidden(f, "Address.Id") == ship.Id.ToString());
        var values = InlineAddress(ship.Id.ToString(), "Houston", Hidden(edited, "Address.Version"));
        values["Address.IsActive"] = "false";
        using var saved = await Post(InlineAddressAction(edited), values);
        Assert.That(await AssertRedirect(saved), Is.EqualTo(path + "#customer-ship-to"));
        var after = await db.ShipTos.AsNoTracking().SingleAsync(a => a.Id == ship.Id);
        Assert.That(after.Address().City, Is.EqualTo("Houston"));
        Assert.That(after.IsActive, Is.False);
        Assert.That((await db.BillTos.AsNoTracking().SingleAsync(a => a.Id == bill.Id)).Address().City, Is.EqualTo("Austin"));
        Assert.That((await db.Customers.AsNoTracking().SingleAsync(a => a.Id == customerId)).Name, Is.EqualTo("Tabbed customer"));
    }

    [Test]
    public async Task Customer_address_errors_retain_the_failed_form_without_overwriting_siblings()
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Tabbed validation"));
        var forms = InlineAddressForms(await Get(path));
        var bill = forms.Single(f => InlineAddressAction(f).Contains("shipTo=False"));
        var values = InlineAddress(Hidden(bill, "Address.Id"), "Invalid city retained");
        values["Address.CountryCode"] = "X";
        values["Input.Name"] = "Do not update the customer";
        using var response = await Post(InlineAddressAction(bill), values);
        var returned = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(returned, Does.Contain("two-letter country code").And.Contain("data-active-tab=\"bill-to\""));
        var failedForms = InlineAddressForms(returned);
        var failed = failedForms.Single(f => Hidden(f, "Address.Id") == values["Address.Id"]);
        Assert.That(failed, Does.Contain("value=\"Invalid city retained\""));
        Assert.That(failedForms.Single(f => InlineAddressAction(f).Contains("shipTo=True")), Does.Not.Contain("Invalid city retained"));
        Assert.That(returned, Does.Contain("value=\"Tabbed validation\""));
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var id = Guid.Parse(CustomerTabPath(path).Split('/').Last());
        Assert.That(await db.BillTos.AnyAsync(a => a.CustomerId == id), Is.False);
        Assert.That(await db.ShipTos.AnyAsync(a => a.CustomerId == id), Is.False);
    }

    [Test]
    public async Task Customer_details_save_independently_and_failed_details_keep_address_tabs()
    {
        var path = CustomerMaintenancePath(await Master("customers", null, "Independent forms"));
        var html = await Get(path);
        var values = new Dictionary<string, string>
        {
            ["Input.Version"] = Hidden(html, "Input.Version"), ["Input.Number"] = Hidden(html, "Input.Number"),
            ["Input.Name"] = "", ["Input.IsActive"] = "true"
        };
        using (var invalid = await Post(path, values))
        {
            var returned = await invalid.Content.ReadAsStringAsync();
            Assert.That(returned, Does.Contain("Name field is required").And.Contain("data-active-tab=\"details\""));
            Assert.That(InlineAddressForms(returned), Has.Length.EqualTo(2));
        }
        values["Input.Name"] = "Updated independently";
        values["Address.Id"] = "not-an-address-uuid";
        using var saved = await Post(path, values);
        await AssertRedirect(saved);
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var id = Guid.Parse(CustomerTabPath(path).Split('/').Last());
        Assert.That((await db.Customers.SingleAsync(c => c.Id == id)).Name, Is.EqualTo("Updated independently"));
        Assert.That(await db.BillTos.AnyAsync(a => a.CustomerId == id), Is.False);
        Assert.That(await db.ShipTos.AnyAsync(a => a.CustomerId == id), Is.False);
    }

    [Test]
    public async Task Customer_inline_address_saves_reject_stale_versions_and_foreign_customer_addresses()
    {
        var owner = CustomerMaintenancePath(await Master("customers", null, "Address owner"));
        var other = CustomerMaintenancePath(await Master("customers", null, "Other customer"));
        var initial = InlineAddressForms(await Get(owner)).Single(f => InlineAddressAction(f).Contains("shipTo=True"));
        var values = InlineAddress(Hidden(initial, "Address.Id"));
        using (var created = await Post(InlineAddressAction(initial), values)) await AssertRedirect(created);
        var form = InlineAddressForms(await Get(owner)).Single(f => Hidden(f, "Address.Id") == values["Address.Id"]);
        values["Address.Version"] = Hidden(form, "Address.Version");
        values["Address.City"] = "Dallas";
        using (var changed = await Post(InlineAddressAction(form), values)) await AssertRedirect(changed);
        using var stale = await Post(InlineAddressAction(form), values);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("Reload the page before saving").And.Contain("data-active-tab=\"ship-to\""));
        var fresh = InlineAddressForms(await Get(owner)).Single(f => Hidden(f, "Address.Id") == values["Address.Id"]);
        values["Address.Version"] = Hidden(fresh, "Address.Version");
        using var foreign = await Post(other + "?handler=Address&shipTo=true", values);
        Assert.That(await foreign.Content.ReadAsStringAsync(), Does.Contain("Address belongs to another customer"));
    }
}
