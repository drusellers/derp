using System.Text.Encodings.Web;
using DERP.Web.Pages;
using DERP.Web.TagHelpers;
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

public sealed class ActionPanelComponentTests
{
    [TestCase(ActionKind.PostVendorInvoice, "payables", "fa-money-check-dollar", "#be185d")]
    [TestCase(ActionKind.PostCustomerInvoice, "receivables", "fa-file-invoice-dollar", "#047857")]
    public async Task Component_owns_shell_role_identity_and_encoded_context_without_document_queries(ActionKind kind, string role, string icon, string color)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "Component test"));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Pages/Shared/_ActionPanelHeader.cshtml", false);
        Assert.That(view.Success, Is.True);
        using var writer = new StringWriter();
        var context = new ViewContext(action, view.View!,
            new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions());
        var component = new ActionPanelTagHelper(services.GetRequiredService<IHtmlHelper>())
        {
            Model = new("example-action", kind, "<script>Partner</script> · Order 000002"), ViewContext = context
        };
        var output = new TagHelperOutput("action-panel", new TagHelperAttributeList
        {
            { "class", "order-finance" }, { "style", "--role-color: red" }
        }, (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetHtmlContent("<p>Selected document review</p><footer class=\"action-panel__footer\">Action footer</footer>")));
        await component.ProcessAsync(new TagHelperContext(new(), new Dictionary<object, object>(), "test"), output);
        output.WriteTo(writer, HtmlEncoder.Default);
        var html = writer.ToString();
        Assert.That(html, Does.Contain("<section").And.Contain("action-panel order-finance")
            .And.Contain($"data-action-kind=\"{kind}\"").And.Contain($"data-role=\"{role}\"")
            .And.Contain($"--role-color: {color}").And.Contain(icon)
            .And.Contain("aria-labelledby=\"example-action-title\"")
            .And.Contain($"<h2 id=\"example-action-title\">{FinanceActionRegistry.Get(kind).Title}</h2>")
            .And.Contain("class=\"action-panel__body\"").And.Contain("Selected document review").And.Contain("Action footer"));
        Assert.That(html, Does.Contain("&lt;script&gt;Partner&lt;/script&gt;").And.Not.Contain("<script>").And.Not.Contain("--role-color: red"));
        Assert.That(html, Does.Not.Contain("<action-panel").And.Not.Contain("model=\""));
    }
}
