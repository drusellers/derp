using DERP.Web.Pages.Setup;

namespace DERP.Web.Tests;

public sealed class ModulePageTests
{
    [Test]
    public void Embedded_catalog_contains_descriptions_and_direct_project_dependencies_including_unhosted_modules()
    {
        var modules = ModuleCatalog.Current;
        Assert.That(modules.Select(module => module.Name), Is.Unique);
        Assert.That(modules.All(module => !string.IsNullOrWhiteSpace(module.Description)), Is.True);
        Assert.That(modules.Single(module => module.Name == "DERP.Sales").Dependencies, Is.EqualTo(new[] { "DERP.Data" }));
        Assert.That(modules.Single(module => module.Name == "DERP.IAM").Category, Is.EqualTo("platform"));
        Assert.That(modules.Single(module => module.Name == "DERP.Data").Description,
            Is.EqualTo("Common PostgreSQL and EF Core infrastructure, auditing and optimistic concurrency."));
        Assert.That(modules.SelectMany(module => module.Dependencies).Except(modules.Select(module => module.Name)), Is.Empty);
    }

    [Test]
    public void Default_view_excludes_hosts_and_mermaid_contains_only_declared_edges()
    {
        Assert.That(ModuleCatalog.Select(false).Any(module => module.Category == "hosts"), Is.False);
        Assert.That(ModuleCatalog.Select(true).Any(module => module.Name == "DERP.Web"), Is.True);
        var diagram = ModuleCatalog.ToMermaid([
            new("DERP.A", "A", "business", ["DERP.B"]),
            new("DERP.B", "B", "platform", ["DERP.C"]),
            new("DERP.C", "C", "platform", [])
        ]);
        Assert.That(diagram, Does.StartWith("flowchart LR").And.Contain("m0 --> m1").And.Contain("m1 --> m2")
            .And.Not.Contain("m0 --> m2").And.Contain("subgraph g1[\"platform\"]"));
    }

    [Test]
    public async Task Page_lists_descriptions_dependencies_and_optional_hosts_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var html = await client.GetStringAsync("/documentation/modules");
        Assert.That(html, Does.Contain("<h1>Modules</h1>").And.Contain("Module directory")
            .And.Contain("DERP.IAM").And.Contain("href=\"#DERP.Data\"")
            .And.Contain("modules-source").And.Contain("/dist/modules.js")
            .And.Contain("aria-current=\"page\"").And.Not.Contain("id=\"DERP.Web\""));
        var all = await client.GetStringAsync("/documentation/modules?includeHosts=true");
        Assert.That(all, Does.Contain("id=\"DERP.Web\"").And.Contain("id=\"DERP.CLI\"")
            .And.Contain("id=\"DERP.Migrations\""));
    }
}
