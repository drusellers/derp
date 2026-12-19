using System.Net;
using System.Text.RegularExpressions;
using DERP.Migrations;
using DERP.Sales;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_orders_use_shared_pagination_and_keep_the_search_status_and_dates()
    {
        const string customerName = "Sales pager";
        var customerId = Guid.Parse(CustomerTabPath(await Master("customers", null, customerName)).Split('/').Last());
        var orderDate = new DateOnly(2026, 2, 3);
        var orders = Enumerable.Range(0, 51).Select(_ => new SalesOrder(customerId, orderDate)).ToArray();
        var outside = new SalesOrder(customerId, orderDate.AddMonths(-1));
        await using (var db = new SalesDbContext(ModuleContexts.Options<SalesDbContext>("sales", connectionString)))
        {
            db.AddRange(orders);
            db.Add(outside);
            await db.SaveChangesAsync();
        }

        const string path = "/sales/orders?Search=Sales%20pager&Status=0&From=2026-02-01&To=2026-02-28";
        var first = await Get(path);
        Assert.That(first, Does.Contain("Showing 1 to 50").And.Contain("Page 1</span>")
            .And.Match("<button[^>]*disabled[^>]*aria-label=\"Previous page\"")
            .And.Not.Contain($"/sales/orders/{outside.Id}"));
        var next = LinkedPage(first, "next");
        Assert.That(next, Does.StartWith("/sales/orders?").And.Contain("Search=Sales%20pager").And.Contain("Status=Draft")
            .And.Contain("From=2026-02-01").And.Contain("To=2026-02-28").And.Contain("PageNumber=2"));
        var last = await Get(next);
        Assert.That(last, Does.Contain("Showing 51 to 51").And.Contain("Page 2</span>")
            .And.Match("<button[^>]*disabled[^>]*aria-label=\"Next page\""));
        var previous = LinkedPage(last, "prev");
        Assert.That(previous, Is.EqualTo(next.Replace("PageNumber=2", "PageNumber=1", StringComparison.Ordinal)));
        Assert.That(await Get(path + "&PageNumber=3"), Does.Contain("No results on page 3").And.Contain("Previous page"));
    }

    private static string LinkedPage(string html, string relation) => WebUtility.HtmlDecode(Regex.Match(html,
        $"<a(?=[^>]*rel=\"{relation}\")[^>]*href=\"([^\"]+)\"").Groups[1].Value);
}
