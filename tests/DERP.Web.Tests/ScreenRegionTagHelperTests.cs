using System.Text.Encodings.Web;
using DERP.Web.TagHelpers;
using DERP.Web.Diagnostics;
using System.Net;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class ScreenRegionTagHelperTests
{
    [TestCase(false, false, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(true, false, true)]
    [TestCase(true, true, true)]
    [TestCase(false, true, true)]
    public async Task Region_preserves_child_content_and_attributes_and_only_renders_prepared_matching_screen_widgets(bool screenMetadata, bool prepared, bool grid)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            screenMetadata ? new EndpointMetadataCollection(new ScreenAttribute(ScreenKeys.CustomerDetail)) : new EndpointMetadataCollection(), "Region test"));
        http.Features.Set(new ComposedScreen(prepared ? ScreenKeys.CustomerDetail : "different.screen",
            new Dictionary<string, IReadOnlyList<LoadedWidget>>
            {
                ["main"] = new[] { new LoadedWidget("sales.customer-details", "/Views/Customers/Widgets/_CustomerDetails.cshtml",
                    new CustomerDetailsModel("C-001", true, "<script>Contact</script>", "contact@example.test", null)) }
            }));
        if (grid) http.Features.Set(new CompositionGrid(ScreenKeys.CustomerDetail));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Views/Customers/Widgets/_CustomerDetails.cshtml", false);
        Assert.That(view.Success, Is.True);
        using var writer = new StringWriter();
        var context = new ViewContext(action, view.View!,
            new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
            new TempDataDictionary(http, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions());
        var region = new ScreenRegionTagHelper(services.GetRequiredService<IHtmlHelper>()) { Name = "main", ViewContext = context };
        var output = new TagHelperOutput("screen-region", new TagHelperAttributeList
        {
            { "name", "main" }, { "aria-label", "Customer information" }, { "class", "custom-region" }
        }, (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetHtmlContent("<p>Static content</p>")));
        await region.ProcessAsync(new TagHelperContext(new(), new Dictionary<object, object>(), "region-test"), output);
        output.WriteTo(writer, HtmlEncoder.Default);
        var html = writer.ToString();
        var decoded = WebUtility.HtmlDecode(html);
        if (grid && screenMetadata)
        {
            Assert.That(decoded, Does.Contain("Region · main"));
            if (prepared) Assert.That(decoded, Does.Contain("Widget · sales.customer-details"));
            else Assert.That(decoded, Does.Not.Contain("Widget ·"));
        }
        else Assert.That(decoded, Does.Not.Contain("composition-grid-label"));
        Assert.That(html, Does.Contain("<section").And.Contain("data-region-key=\"main\"").And.Contain("class=\"custom-region\"")
            .And.Contain("aria-label=\"Customer information\"").And.Contain("<p>Static content</p>"));
        Assert.That(html, Does.Not.Contain("<screen-region").And.Not.Contain("name=\"main\""));
        if (screenMetadata && prepared)
        {
            Assert.That(html, Does.Contain("data-widget-key=\"sales.customer-details\"").And.Contain("&lt;script&gt;Contact&lt;/script&gt;").And.Not.Contain("<script>"));
            Assert.That(html.IndexOf("Static content", StringComparison.Ordinal), Is.LessThan(html.IndexOf("Customer details", StringComparison.Ordinal)));
        }
        else Assert.That(html, Does.Not.Contain("data-widget-key").And.Not.Contain("Contact"));
    }
}
