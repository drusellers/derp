using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions.Resources;
using DERP.Web.Api;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ResourceCatalogWebTests
{
    [Test]
    public void HTTP_discovery_rejects_unknown_duplicate_and_invalid_projection_metadata()
    {
        var endpoint = new ApiDescription
        {
            HttpMethod = "GET", RelativePath = "api/test",
            ActionDescriptor = new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()
        };
        var provider = new TestDescriptions(endpoint);
        endpoint.ActionDescriptor.EndpointMetadata = [new ResourceEndpointMetadata(["unknown"], "inspect", "read")];
        Assert.Throws<InvalidOperationException>(() => provider.DiscoverResourceSurfaces());
        var resource = new ResourceEndpointMetadata(["customers.customers"], "inspect", "read");
        endpoint.ActionDescriptor.EndpointMetadata = [resource, resource];
        Assert.Throws<InvalidOperationException>(() => provider.DiscoverResourceSurfaces());
        endpoint.ActionDescriptor.EndpointMetadata = [resource with { ProjectionId = "planning.shortages" }];
        Assert.Throws<InvalidOperationException>(() => provider.DiscoverResourceSurfaces());
        endpoint.ActionDescriptor.EndpointMetadata = [resource with { ResourceIds = ["customers.customers", "customers.customers"] }];
        Assert.Throws<InvalidOperationException>(() => provider.DiscoverResourceSurfaces());
        endpoint.ActionDescriptor.EndpointMetadata = [resource];
        var discovered = provider.DiscoverResourceSurfaces().Single();
        Assert.That(discovered.Surface.Invocation, Is.EqualTo("/api/test"));
        Assert.That(discovered.Surface.HttpMethod, Is.EqualTo("GET"));
    }

    private sealed class TestDescriptions(ApiDescription endpoint) : IApiDescriptionGroupCollectionProvider
    {
        public ApiDescriptionGroupCollection ApiDescriptionGroups { get; } = new([new("Test", [endpoint])], 1);
    }

    [Test]
    public async Task Catalog_is_read_only_database_independent_deterministic_and_contains_no_values()
    {
        const string secret = "catalog-test-secret-not-for-discovery";
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=derp;Password=" + secret + ";Timeout=1;Command Timeout=1",
            ["Email:ApiKey"] = secret, ["Llm:OpenAi:ApiKey"] = secret
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/api/resources");
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        var resources = data.GetProperty("resources").EnumerateArray().ToDictionary(r => r.GetProperty("id").GetString()!);
        var formats = resources.Values.SelectMany(r => r.GetProperty("surfaces").EnumerateArray())
            .Where(s => s.TryGetProperty("format", out _)).Select(s => s.GetProperty("format").GetString()).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(root.GetProperty("meta").GetProperty("schemaVersion").GetString(), Is.EqualTo("0.1"));
            Assert.That(data.GetProperty("catalogVersion").GetString(), Is.EqualTo("1"));
            Assert.That(data.GetProperty("coverage").GetString(), Does.Contain("All implemented business resources"));
            Assert.That(resources["customers.customers"].GetProperty("dataClass").GetString(), Is.EqualTo("master"));
            Assert.That(resources["sales.orders"].GetProperty("dataClass").GetString(), Is.EqualTo("transaction"));
            Assert.That(resources["payment-terms.definitions"].GetProperty("dataClass").GetString(), Is.EqualTo("configuration"));
            Assert.That(resources["functional-design.evidence"].GetProperty("dataClass").GetString(), Is.EqualTo("transaction"));
            Assert.That(resources.Values.SelectMany(r => r.GetProperty("surfaces").EnumerateArray())
                .Any(s => s.GetProperty("invocation").GetString() == "/api/mdm/customers"), Is.False);
            Assert.That(json, Does.Not.Contain(secret).And.Not.Contain("Host=127.0.0.1").And.Not.Contain("storageOwners").And.Not.Contain("storageExclusions"));
            Assert.That(formats, Does.Not.Contain("yaml").And.Not.Contain("parquet"));
        });
        Assert.That(await client.GetStringAsync("/api/resources"), Is.EqualTo(json));
        using var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var post = await client.PostAsync("/api/resources", null);
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task Every_business_HTTP_endpoint_is_declared_and_actual_routes_are_the_only_HTTP_surfaces()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var descriptions = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var endpoints = descriptions.ApiDescriptionGroups.Items.SelectMany(g => g.Items)
            .Where(a => a.RelativePath is { } p && (p == "api/" || p.StartsWith("api/", StringComparison.Ordinal))).ToArray();
        foreach (var endpoint in endpoints)
        {
            var business = endpoint.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().ToArray();
            var platform = endpoint.ActionDescriptor.EndpointMetadata.OfType<ResourcePlatformEndpointMetadata>().ToArray();
            Assert.That(business.Length + platform.Length, Is.EqualTo(1), endpoint.HttpMethod + " " + endpoint.RelativePath);
        }
        var catalog = factory.Services.GetRequiredService<ResourceCatalog>().Current;
        var surfaces = catalog.Resources.SelectMany(r => r.Surfaces).Concat(catalog.Projections.SelectMany(p => p.Surfaces))
            .Where(s => s.Channel == "http").ToArray();
        Assert.That(surfaces.Length, Is.EqualTo(endpoints.Count(a => a.ActionDescriptor.EndpointMetadata.OfType<ResourceEndpointMetadata>().Any())));
        foreach (var surface in surfaces)
            Assert.That(endpoints.Any(a => "/" + a.RelativePath == surface.Invocation && a.HttpMethod == surface.HttpMethod), Is.True, surface.Invocation);
        var readPost = catalog.Projections.Single(p => p.Id == "planning.proposal-preview").Surfaces
            .Single(s => s.ActionId == "bulk-refresh-preview" && s.Channel == "http");
        Assert.That(readPost.HttpMethod, Is.EqualTo("POST"));
        Assert.That(readPost.Effect, Is.EqualTo("read"));
        // Being an input to an AP write must never advertise a vendor write API.
        Assert.That(catalog.Resources.Single(r => r.Id == "vendors.vendors").Surfaces.Any(s => s.Channel == "http" && s.Effect == "write"), Is.False);
        var postInvoice = catalog.Resources.Single(r => r.Id == "payables.invoices").Surfaces.Single(s => s.Channel == "http" && s.ActionId == "post");
        Assert.That(postInvoice.RelatedResources, Does.Contain("gl.journals"));
        Assert.That(catalog.Projections.Single(p => p.Id == "planning.atp").Surfaces.All(s => s.Channel != "http"), Is.True);
    }

    [Test]
    public async Task UI_surfaces_resolve_to_registered_Razor_pages_and_are_navigation_only()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<PageActionDescriptor>() is not null)
            .Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var catalog = factory.Services.GetRequiredService<ResourceCatalog>().Current;
        var surfaces = catalog.Resources.SelectMany(r => r.Surfaces).Concat(catalog.Projections.SelectMany(p => p.Surfaces))
            .Where(s => s.Channel == "ui").ToArray();
        foreach (var surface in surfaces)
        {
            Assert.That(endpoints, Does.Contain(surface.Invocation), surface.Invocation);
            Assert.That(surface.Effect, Is.EqualTo("read"));
            Assert.That(surface.HttpMethod, Is.Null);
        }
    }

    [Test]
    public async Task Root_and_schema_preserve_existing_contracts_with_additive_discovery_links()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        foreach (var path in new[] { "/api", "/api/schema" })
        {
            using var document = JsonDocument.Parse(await client.GetStringAsync(path));
            Assert.That(document.RootElement.GetProperty("links").GetProperty("resources").GetProperty("href").GetString(), Is.EqualTo("/api/resources"));
            Assert.That(document.RootElement.GetProperty("meta").GetProperty("schemaVersion").GetString(), Is.EqualTo("0.1"));
        }
        using var schema = JsonDocument.Parse(await client.GetStringAsync("/api/schema"));
        Assert.That(schema.RootElement.GetProperty("data").GetProperty("resources").EnumerateArray()
            .Single(r => r.GetProperty("name").GetString() == "supplier-items").GetProperty("path").GetString(), Is.EqualTo("/api/pms/purchasing/supplier-items"));
    }

    [Test]
    public async Task Reference_displays_and_searches_classification_and_projection_sources_read_only()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/api?q=master");
        Assert.That(html, Does.Contain("Business resource catalog").And.Contain("customers.addresses").And.Contain("master")
            .And.Contain("Capabilities describe implemented entry points"));
        var projections = await client.GetStringAsync("/documentation/api?q=planning.shortages");
        Assert.That(projections, Does.Contain("Projection:").And.Contain("Shortages").And.Contain("stock.movements")
            .And.Contain("the inquiry is not a persisted resource"));
        var main = projections[projections.IndexOf("<main", StringComparison.Ordinal)..projections.IndexOf("</main>", StringComparison.Ordinal)];
        Assert.That(main, Does.Not.Contain("method=\"post\""));
    }
}
