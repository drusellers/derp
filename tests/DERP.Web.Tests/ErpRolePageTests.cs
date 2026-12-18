using DERP.Abstractions;
using DERP.Web.Pages.Setup;

namespace DERP.Web.Tests;

public sealed class ErpRolePageTests
{
    [Test]
    public async Task Roles_page_and_graph_share_named_duotone_role_badges_without_database_access()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/setup/roles");
        Assert.That(html, Does.Contain("ERP roles and contacts").And.Contain("not login accounts"));
        Assert.That(html, Does.Contain("https://kit.fontawesome.com/68fe9709d9.js"));
        foreach (var role in ErpRoles.BusinessOwners)
        {
            Assert.That(html, Does.Contain(role.Name).And.Contain(role.Icon).And.Contain(role.Color));
            Assert.That(html, Does.Contain($"id=\"{role.Id}\""));
        }
        Assert.That(html, Does.Contain("erp-role-card__label\">Business role</p>")
            .And.Contain("role-action-header")
            .And.Contain("erp-role-card__name"));
        Assert.That(html, Does.Not.Contain("Decision-graph action"));
        var graph = await client.GetStringAsync("/setup/decision-graphs/sales/ShipOrder");
        Assert.That(graph, Does.Contain("Business owner:").And.Contain("fa-duotone fa-warehouse"));
    }

    [TestCase("sales", "SubmitOrder", "sales")]
    [TestCase("sales", "PostInvoice", "receivables")]
    [TestCase("purchasing", "PostVendorPayment", "payables")]
    [TestCase("purchasing", "ReceivePurchaseOrder", "warehouse")]
    [TestCase("planning", "RefreshPurchaseProposals", "planning")]
    public void Graph_orientation_maps_to_a_business_role(string process, string operation, string role)
    {
        var model = new DecisionGraphsModel { PageContext = new() { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext(), RouteData = new() } };
        model.OnGet(process, operation);
        Assert.That(model.ResponsibleRole.Id, Is.EqualTo(role));
    }
}
