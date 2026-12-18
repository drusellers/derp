using DERP.Abstractions;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Open_work_overview_links_every_department_without_changing_role_preference()
    {
        using var scope = factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<OpenWorkQuery>();
        var html = await Get("/open-work");
        Assert.That(html, Does.Contain("Department overview").And.Contain("not unique documents"));
        foreach (var role in ErpRoles.BusinessOwners)
        {
            var card = new DepartmentWork(role, await query.Load(role.Id, new QueryCollection(), CancellationToken.None));
            Assert.That(html, Does.Contain("href=\"/open-work?role=" + role.Id + "\""));
            Assert.That(html, Does.Contain("department-work--" + card.State));
        }
        var detail = await Get("/open-work?role=sales");
        Assert.That(detail, Does.Contain("All departments").And.Not.Contain("Department overview"));
    }

    [Test]
    public async Task Open_work_queries_every_role_with_exact_counts_and_bounded_results()
    {
        using var scope = factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<OpenWorkQuery>();
        foreach (var role in ErpRoles.BusinessOwners)
        {
            var sections = await query.Load(role.Id, new QueryCollection(), CancellationToken.None);
            Assert.That(sections, Is.Not.Empty, role.Id);
            var html = await Get("/open-work?role=" + role.Id);
            Assert.That(html, Does.Contain("Company-wide work").And.Contain("not your login or permissions"));
            Assert.That(html, Does.Not.Contain("Work unavailable."));
            Assert.That(html, Does.Contain("""href="/open-work">All departments</a>"""));
            foreach (var link in OpenWorkQuery.Shortcuts(role.Id))
                Assert.That(html, Does.Contain(link.Label));
            foreach (var section in sections)
            {
                Assert.That(section.Unavailable, Is.False, role.Id + "/" + section.Id);
                Assert.That(section.Count, Is.GreaterThanOrEqualTo(section.Rows.Count));
                Assert.That(section.Rows.Count, Is.LessThanOrEqualTo(20));
            }
        }
    }

    [Test]
    public async Task Administrator_work_view_links_to_the_hub_without_business_queues()
    {
        var html = await Get("/open-work?role=administrator");
        Assert.That(html, Does.Contain("Administrator").And.Contain("Open System Administration")
            .And.Contain("This role has no business work queues.").And.Not.Contain("Work unavailable."));
    }

    [Test]
    public async Task Open_work_tracks_drafts_rejections_partial_billing_and_cancelled_invoice_coverage()
    {
        const string customer = "WORK-C", item = "WORK-I";
        await Master("customers", customer, "Work customer");
        await Master("items", item, "Work item");
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = customer, ["Input.Date"] = "2026-01-15" });
        var id = Guid.Parse(sale.Split('/').Last());
        async Task<bool> Contains(string role, string section) => await FindWork(role, section, id) is not null;
        Assert.That(await Contains("sales", "draft-orders"), Is.True);
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "5", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        Assert.That(await Contains("sales", "draft-orders"), Is.False);
        Assert.That(await Contains("warehouse", "shipping"), Is.True);
        Assert.That(await Contains("planning", "demand-schedules"), Is.True);
        Assert.That(await Contains("receivables", "billing"), Is.True);
        await Master("warehouses", "WORK-L", "Work warehouse");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "WORK-L", ["Input.Date"] = "2099-01-15" });
        Assert.That(await Contains("planning", "demand-schedules"), Is.False);
        var invoice = await OrderAction(sale, "PrepareInvoice");
        Assert.That(await Contains("receivables", "billing"), Is.False);
        await InvoiceAction(invoice, "Cancel", new() { ["Input.Reason"] = "Release work coverage" });
        Assert.That(await Contains("receivables", "billing"), Is.True);
    }
}

public sealed class OpenWorkPageValidationTests
{
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("100001")]
    [TestCase("x")]
    [TestCase("1&shippingPage=2")]
    public void Invalid_pages_are_rejected(string page)
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new("?shippingPage=" + page);
        Assert.Throws<ArgumentException>(() => OpenWorkQuery.Page(context.Request.Query, "shipping"));
    }
}
