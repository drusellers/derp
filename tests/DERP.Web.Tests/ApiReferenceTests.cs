using System.Net;
using DERP.Web.Pages.Setup;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ApiReferenceTests
{
    [Test]
    public async Task Reference_uses_host_metadata_and_excludes_non_api_routes_and_services()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", "derp.workspace-role=setup");
        var provider = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var model = new ApiModel(provider, factory.Services.GetRequiredService<DERP.Web.Api.ResourceCatalog>());
        model.OnGet(null);
        var endpoints = model.Sections.SelectMany(section => section.Modules).SelectMany(module => module.Endpoints).ToArray();
        Assert.That(endpoints.Length, Is.GreaterThan(20));
        Assert.That(endpoints.All(a => a.RelativePath!.StartsWith("api/")), Is.True);
        Assert.That(endpoints.SelectMany(a => a.ParameterDescriptions).Select(p => p.Name),
            Does.Not.Contain("p").And.Not.Contain("ct"));
        var root = endpoints.Single(a => a.RelativePath == "api/");
        Assert.That(ApiModel.Summary(root), Is.EqualTo("Returns the DERP API root document."));
        var create = endpoints.Single(a => a.RelativePath == "api/fms/payables/invoices" && a.HttpMethod == "POST");
        Assert.That(create.ParameterDescriptions.Single().Type.Name, Is.EqualTo("CreateExpenseBillRequest"));

        using var response = await client.GetAsync("/documentation/api");
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("<h1>API reference</h1>").And.Contain("/css/api-reference.css")
            .And.Contain("ASP.NET API Explorer").And.Contain("CreateExpenseBillRequest")
            .And.Contain("Returns the DERP API root document.")
            .And.Contain("aria-current=\"page\""));
        var main = html[html.IndexOf("<main", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
        Assert.That(main, Does.Not.Contain("method=\"post\""));
    }

    [Test]
    public async Task Subsystem_organization_preserves_every_endpoint_once_and_respects_primary_ownership()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var provider = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var catalog = factory.Services.GetRequiredService<DERP.Web.Api.ResourceCatalog>();
        var model = new ApiModel(provider, catalog);
        model.OnGet(null);
        var endpoints = model.Sections.SelectMany(section => section.Modules).SelectMany(module => module.Endpoints).ToArray();
        var discovered = provider.ApiDescriptionGroups.Items.SelectMany(group => group.Items)
            .Where(api => api.RelativePath is { } path && (path.Equals("api", StringComparison.OrdinalIgnoreCase) || path.StartsWith("api/", StringComparison.OrdinalIgnoreCase))).ToArray();
        Assert.That(endpoints, Is.EquivalentTo(discovered));
        Assert.That(endpoints.Distinct().Count(), Is.EqualTo(endpoints.Length));
        Assert.That(model.Sections.Take(6).All(section => section.IsSubsystem), Is.True);
        Assert.That(model.Sections.Where(section => section.IsSubsystem).Select(section => section.Key),
            Is.EquivalentTo(new[] { "oms", "wms", "fms", "pms", "ims", "mdm" }));
        Assert.That(model.Sections.Skip(6).All(section => !section.IsSubsystem), Is.True);

        Microsoft.AspNetCore.Mvc.ApiExplorer.ApiDescription Resource(string resource, string tag) => endpoints.First(api =>
            ApiModel.Tag(api) == tag && api.ActionDescriptor.EndpointMetadata.OfType<DERP.Abstractions.Resources.ResourceEndpointMetadata>()
                .Any(binding => binding.ProjectionId is null && binding.ResourceIds[0] == resource));
        Assert.That(ApiOrganization.Place(Resource("sales.shipments", "Warehouse"), catalog.Current).Key, Is.EqualTo("oms"));
        Assert.That(ApiOrganization.Place(Resource("warehouse.allocations", "Warehouse"), catalog.Current).Key, Is.EqualTo("wms"));
        Assert.That(ApiOrganization.Place(Resource("customers.addresses", "Sales tax and addresses"), catalog.Current).Key, Is.EqualTo("mdm"));
        Assert.That(ApiOrganization.Place(Resource("purchasing.supplier-items", "Planning and purchasing"), catalog.Current).Key, Is.EqualTo("pms"));
        Assert.That(ApiOrganization.ProjectionOwners.Keys, Is.EquivalentTo(catalog.Current.Projections.Select(projection => projection.Id)));
        Assert.That(ApiOrganization.ProjectionOwners.Values.All(owner => ModuleCatalog.Current.Any(module => module.Name == owner)), Is.True);
        model.OnGet("WMS");
        Assert.That(model.Sections.Select(section => section.Key), Is.EqualTo(new[] { "wms" }));
        model.OnGet("DERP.Purchasing");
        Assert.That(model.Sections.Select(section => section.Key), Is.EqualTo(new[] { "pms" }));

        var html = await client.GetStringAsync("/documentation/api?q=WMS");
        Assert.That(html, Does.Contain("Warehouse Management System").And.Contain("id=\"api-section-wms\"")
            .And.Contain("DERP.WarehouseManagement").And.Not.Contain("id=\"api-section-pms\""));
    }

    [Test]
    public async Task Operational_routes_are_canonical_under_their_subsystem_without_legacy_aliases()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var provider = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var catalog = factory.Services.GetRequiredService<DERP.Web.Api.ResourceCatalog>();
        var model = new ApiModel(provider, catalog);
        model.OnGet(null);
        var endpoints = model.Sections.SelectMany(section => section.Modules).SelectMany(module => module.Endpoints).ToArray();
        var database = endpoints.Where(e => e.RelativePath?.StartsWith("api/database/", StringComparison.Ordinal) == true).ToArray();
        Assert.That(database.Select(e => e.HttpMethod + "|" + e.RelativePath), Is.EquivalentTo(new[]
        {
            "GET|api/database/status", "GET|api/database/activity", "GET|api/database/activity/{sessionKey}",
            "GET|api/database/queries", "GET|api/database/queries/{statementKey}", "GET|api/database/locks",
            "GET|api/database/storage", "GET|api/database/storage/tables", "GET|api/database/storage/tables/{tableKey}",
            "GET|api/database/migrations", "GET|api/database/extensions"
        }));
        Assert.That(endpoints.Except(database).Count(), Is.GreaterThanOrEqualTo(200), "Existing operational coverage is retained.");
        Assert.That(endpoints.Count(e => e.RelativePath?.StartsWith("api/events", StringComparison.Ordinal) == true), Is.EqualTo(17));
        var routeKeys = endpoints.Select(api => api.HttpMethod + "|" + api.RelativePath).ToHashSet(StringComparer.Ordinal);
        var business = endpoints.Select(api => (Api: api, Placement: ApiOrganization.Place(api, catalog.Current)))
            .Where(entry => entry.Placement.IsSubsystem).ToArray();
        Assert.That(business, Has.Length.EqualTo(119));
        foreach (var (api, placement) in business)
        {
            var prefix = $"api/{placement.Key}/";
            Assert.That(api.RelativePath, Does.StartWith(prefix), api.HttpMethod + " " + api.RelativePath);
            var legacy = "api/" + api.RelativePath![prefix.Length..];
            Assert.That(routeKeys, Does.Not.Contain(api.HttpMethod + "|" + legacy), "Legacy business route should not remain registered.");
        }
        foreach (var path in new[] { "/api", "/api/schema", "/api/resources", "/api/antiforgery" })
        {
            using var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        }
        foreach (var path in new[] { "/api/payables/bill-options", "/api/planning/shortages", "/api/warehouse/work" })
        {
            using var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), path);
        }
    }

    [Test]
    public async Task Search_is_read_only_case_insensitive_encoded_and_works_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/api?q=PAYABLES");
        Assert.That(html, Does.Contain("/api/fms/payables/invoices").And.Not.Contain("/api/ims/planning/shortages"));
        html = await client.GetStringAsync("/documentation/api?q=" + Uri.EscapeDataString("<script>alert(1)</script>"));
        Assert.That(html, Does.Contain("No endpoints match your search.")
            .And.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
        html = await client.GetStringAsync("/documentation/api?q=GET");
        Assert.That(html, Does.Contain("api-method\">GET").And.Not.Contain("api-method\">POST"));
    }
}
