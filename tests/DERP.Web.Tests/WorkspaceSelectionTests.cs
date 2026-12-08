using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Http;

namespace DERP.Web.Tests;

public sealed class WorkspaceSelectionTests
{
    [Test]
    public void Selection_follows_role_bindings_then_starter_then_first_active()
    {
        var document = new WorkspaceNavigationRegistry(new NavigationRegistry()).Defaults;
        Assert.That(WorkspaceNavigationResolver.Select(document, null).Id, Is.EqualTo(NavigationRegistry.SalesWorkspaceId));
        var finance = document.Workspaces[3];
        Assert.That(WorkspaceNavigationResolver.Select(document, "accounting").Id, Is.EqualTo(finance.Id));
        document = document with { Workspaces = document.Workspaces.Reverse().ToArray() };
        Assert.That(WorkspaceNavigationResolver.Select(document, "invalid").Id, Is.EqualTo(NavigationRegistry.SalesWorkspaceId));
        // Old saved format-1 documents with no role IDs inherit the code-defined role mapping.
        var legacy = document with { Workspaces = document.Workspaces.Select(w => w with { RoleIds = null }).ToArray() };
        Assert.That(WorkspaceNavigationResolver.Select(legacy, "accounting").Id, Is.EqualTo(finance.Id));
        document = document with { Workspaces = document.Workspaces.Select(w => w with { Active = w.Id != finance.Id }).ToArray() };
        Assert.That(WorkspaceNavigationResolver.Select(document, "accounting").Id, Is.EqualTo(document.Workspaces[0].Id));
        var custom = new DERP.UserInterfaceManagement.WorkspaceDefinition(Guid.NewGuid(), "Custom", true, [], ["accounting"]);
        document = document with { Workspaces = document.Workspaces.Select(w => w with { RoleIds = [] }).Append(custom).ToArray() };
        Assert.That(WorkspaceNavigationResolver.Select(document, "accounting").Id, Is.EqualTo(custom.Id));
    }
    [TestCase("/Sales/Orders/Approvals", "sales-approvals", "page")]
    [TestCase("/Sales/Orders/Edit", "sales-orders", "location")]
    [TestCase("/Finance/TrialBalance", "trial-balance", "page")]
    [TestCase("/MasterData/Items/Edit", "items", "location")]
    public void Exact_destinations_win_over_sections(string page, string expected, string current)
    {
        var context = new DefaultHttpContext(); context.Request.RouteValues["page"] = page;
        var matches = new NavigationRegistry().All.Select(d => (d.Id, Match: WorkspaceNavigationResolver.Match(d, context)))
            .OrderByDescending(m => m.Match.Score).ToArray();
        Assert.That(matches[0].Id, Is.EqualTo(expected));
        Assert.That(matches[0].Match.Current, Is.EqualTo(current));
    }
    [TestCase("Customers", "Detail", "customers")]
    [TestCase("MasterRecords", "Vendor", "vendors")]
    [TestCase("MasterRecords", "Item", "items")]
    [TestCase("MasterRecords", "Warehouse", "warehouses")]
    public void Composed_records_match_their_collection(string controller, string action, string expected)
    {
        var context = new DefaultHttpContext(); context.Request.RouteValues["controller"] = controller; context.Request.RouteValues["action"] = action;
        var matches = new NavigationRegistry().All.Where(d => WorkspaceNavigationResolver.Match(d, context).Score > 0).ToArray();
        Assert.That(matches.Select(d => d.Id), Is.EqualTo(new[] { expected }));
    }
}
