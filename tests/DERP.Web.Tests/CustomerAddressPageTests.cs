using System.Net;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task Customer_address_form_creates_both_roles(bool same)
    {
        var customer = await Master("customers", null, "Address form customer");
        var id = Guid.Parse(Regex.Match(customer, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var path = $"/master-data/customers/{id}/addresses";
        var html = await Get(path);
        Assert.That(html, Does.Contain("Ship to same as bill to").And.Contain("hx-post=").And.Contain("x-model=\"sameAsBilling\""));
        var values = new Dictionary<string, string>
        {
            ["Input.Id"] = Hidden(html, "Input.Id"), ["Shipping.Id"] = Hidden(html, "Shipping.Id"),
            ["SameAsBilling"] = same.ToString(),
        };
        void Address(string prefix, string city)
        {
            values[prefix + ".Code"] = "MAIN";
            values[prefix + ".Name"] = "Recipient";
            values[prefix + ".Line1"] = "1 Main St";
            values[prefix + ".City"] = city;
            values[prefix + ".Region"] = "TX";
            values[prefix + ".PostalCode"] = "78701";
            values[prefix + ".CountryCode"] = "US";
            values[prefix + ".IsActive"] = "true";
        }
        Address("Input", "Austin");
        if (!same) Address("Shipping", "Dallas");
        using var saved = await Post(path + "?handler=Pair", values);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await saved.Content.ReadAsStringAsync());
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        var bill = await db.BillTos.SingleAsync(a => a.CustomerId == id);
        var ship = await db.ShipTos.SingleAsync(a => a.CustomerId == id);
        Assert.That(bill.Address().City, Is.EqualTo("Austin"));
        Assert.That(ship.Address().City, Is.EqualTo(same ? "Austin" : "Dallas"));
        Assert.That(ship.Id, Is.Not.EqualTo(bill.Id));

        // Existing addresses still use version-checked, single-role edits.
        var edit = path + $"?addressId={ship.Id}&shipTo=true";
        var editHtml = await Get(edit);
        values.Clear();
        values["Input.Id"] = ship.Id.ToString();
        values["Input.Version"] = Hidden(editHtml, "Input.Version");
        values["Input.ShipTo"] = "true";
        Address("Input", "Houston");
        using var updated = await Post(edit, values);
        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await db.ShipTos.AsNoTracking().SingleAsync(a => a.Id == ship.Id)).Address().City, Is.EqualTo("Houston"));
        Assert.That((await db.BillTos.AsNoTracking().SingleAsync(a => a.Id == bill.Id)).Address().City, Is.EqualTo("Austin"));
    }

    [Test]
    public async Task Invalid_shipping_address_does_not_save_billing_address()
    {
        var customer = await Master("customers", null, "Invalid address customer");
        var id = Guid.Parse(Regex.Match(customer, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var path = $"/master-data/customers/{id}/addresses";
        using var response = await Post(path + "?handler=Pair", new()
        {
            ["SameAsBilling"] = "false", ["Input.Code"] = "MAIN", ["Input.Name"] = "Billing",
            ["Input.Line1"] = "1 Main St", ["Input.City"] = "Austin", ["Input.Region"] = "TX",
            ["Input.PostalCode"] = "78701", ["Input.CountryCode"] = "US",
            ["Shipping.Code"] = "MAIN", ["Shipping.Name"] = "Shipping", ["Shipping.Line1"] = "2 Main St",
            ["Shipping.City"] = "Dallas", ["Shipping.Region"] = "TX", ["Shipping.PostalCode"] = "75001",
            ["Shipping.CountryCode"] = "X",
        });
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("two-letter country code"));
        await using var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString));
        Assert.That(await db.BillTos.AnyAsync(a => a.CustomerId == id), Is.False);
        Assert.That(await db.ShipTos.AnyAsync(a => a.CustomerId == id), Is.False);
    }
}
