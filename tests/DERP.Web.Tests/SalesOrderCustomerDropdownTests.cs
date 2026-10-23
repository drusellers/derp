using System.Net;
using System.Text.RegularExpressions;
using DERP.Customers;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task New_sales_order_lists_active_customers_and_preserves_selection_on_errors()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var active = "SELECT-A-" + suffix;
        var inactive = "SELECT-I-" + suffix;
        await Master("customers", active, "Dropdown customer");
        await Master("customers", inactive, "Inactive dropdown customer");
        await using (var db = new CustomersDbContext(ModuleContexts.Options<CustomersDbContext>("customers", connectionString)))
        {
            var customer = await db.Customers.SingleAsync(c => c.Number == inactive);
            customer.Deactivate();
            await db.SaveChangesAsync();
        }

        const string path = "/order-to-cash/orders/new";
        var html = await Get(path);
        var select = Regex.Match(html, """<select[^>]*name="Input.PartnerNumber"[^>]*>[\s\S]*?</select>""").Value;
        Assert.That(select, Does.Contain("Select a customer"));
        Assert.That(WebUtility.HtmlDecode(select), Does.Contain(active + " · Dropdown customer"));
        Assert.That(select, Does.Not.Contain(inactive));

        foreach (var date in new[] { "", "2026-01-15" })
        {
            using var response = await Post(path, new()
            {
                ["Input.Id"] = Guid.Empty.ToString(), ["Input.CommandId"] = Guid.NewGuid().ToString(),
                ["Input.PartnerNumber"] = active, ["Input.Date"] = date,
            });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var returned = await response.Content.ReadAsStringAsync();
            var selected = Regex.Match(returned, $"""<option(?=[^>]*value="{active}")(?=[^>]*selected)[^>]*>""").Value;
            Assert.That(selected, Is.Not.Empty, "Keep the selected customer after validation or command errors.");
            Assert.That(returned, Does.Not.Contain(inactive));
        }

        await Create(path, new() { ["Input.PartnerNumber"] = active, ["Input.Date"] = "2026-01-15" });
    }
}
