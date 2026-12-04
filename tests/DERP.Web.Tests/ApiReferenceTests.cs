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
        var endpoints = model.Groups.SelectMany(g => g).ToArray();
        Assert.That(endpoints.Length, Is.GreaterThan(20));
        Assert.That(endpoints.All(a => a.RelativePath!.StartsWith("api/")), Is.True);
        Assert.That(endpoints.SelectMany(a => a.ParameterDescriptions).Select(p => p.Name),
            Does.Not.Contain("p").And.Not.Contain("ct"));
        var root = endpoints.Single(a => a.RelativePath == "api/");
        Assert.That(ApiModel.Summary(root), Is.EqualTo("Returns the DERP API root document."));
        var create = endpoints.Single(a => a.RelativePath == "api/payables/invoices" && a.HttpMethod == "POST");
        Assert.That(create.ParameterDescriptions.Single().Type.Name, Is.EqualTo("CreateExpenseBillRequest"));

        using var response = await client.GetAsync("/documentation/api");
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("<h1>Api</h1>").And.Contain("/css/api-reference.css")
            .And.Contain("ASP.NET API Explorer").And.Contain("CreateExpenseBillRequest")
            .And.Contain("Returns the DERP API root document.")
            .And.Contain("aria-current=\"page\""));
        var main = html[html.IndexOf("<main", StringComparison.Ordinal)..html.IndexOf("</main>", StringComparison.Ordinal)];
        Assert.That(main, Does.Not.Contain("method=\"post\""));
    }

    [Test]
    public async Task Search_is_read_only_case_insensitive_encoded_and_works_without_javascript()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/documentation/api?q=PAYABLES");
        Assert.That(html, Does.Contain("/api/payables/invoices").And.Not.Contain("/api/planning/shortages"));
        html = await client.GetStringAsync("/documentation/api?q=" + Uri.EscapeDataString("<script>alert(1)</script>"));
        Assert.That(html, Does.Contain("No endpoints match your search.")
            .And.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
        html = await client.GetStringAsync("/documentation/api?q=GET");
        Assert.That(html, Does.Contain("api-method\">GET").And.Not.Contain("api-method\">POST"));
    }
}
