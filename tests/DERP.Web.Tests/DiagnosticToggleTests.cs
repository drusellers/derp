using DERP.Web.Widgets.Customers;
using System.Net;
using System.Text.RegularExpressions;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class DiagnosticToggleTests
{
    [TestCase(false, false, true)]
    [TestCase(true, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, true, true)]
    [TestCase(false, false, false)]
    public async Task Native_get_toggles_preserve_other_query_values_and_only_remove_the_selected_mode(bool trace, bool grid, bool screen)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "GET";
        http.Request.Path = "/master-data/customers/example/detail";
        http.Request.QueryString = new QueryString("?q=%3Cscript%3E&tag=a&tag=b&DEBUG=&GRID=");
        if (screen) http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            new EndpointMetadataCollection(new ScreenAttribute(CustomerScreens.Detail)), "Customer detail"));
        if (trace) http.Features.Set(new DiagnosticCapture(new string('a', 32)));
        if (grid) http.Features.Set(new CompositionGrid(CustomerScreens.Detail));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Pages/Shared/_DiagnosticToggles.cshtml", false);
        Assert.That(view.Success, Is.True);
        using var writer = new StringWriter();
        var context = new ViewContext(action, view.View!,
            new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
            new TempDataDictionary(http, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions());
        await view.View!.RenderAsync(context);
        var html = writer.ToString();
        var forms = Regex.Matches(html, "<form[\\s\\S]*?</form>").Select(m => m.Value).ToArray();
        Assert.That(forms, Has.Length.EqualTo(2));
        for (var i = 0; i < forms.Length; i++)
        {
            var form = forms[i];
            var mode = i == 0 ? "debug" : "grid";
            var active = i == 0 ? trace : grid;
            Assert.That(form, Does.Contain("method=\"get\"").And.Contain("autocomplete=\"off\"")
                .And.Contain("name=\"q\" value=\"&lt;script&gt;\"").And.Contain("name=\"tag\" value=\"a\"").And.Contain("name=\"tag\" value=\"b\""));
            Assert.That(form, Does.Not.Contain("<script>").And.Not.Contain("type=\"hidden\" name=\"" + mode.ToUpperInvariant() + "\""));
            // Omitting action preserves the browser's current path/base and fragment on GET submission.
            Assert.That(form, Does.Not.Contain("action="));
            var button = Regex.Match(form, "<button[\\s\\S]*?</button>").Value;
            Assert.That(button, Does.Contain("aria-pressed=\"" + (screen && active ? "true" : "false") + "\""));
            if (screen) Assert.That(button, Does.Not.Contain("disabled"));
            else Assert.That(button, Does.Contain("disabled"));
            if (screen && active) Assert.That(button, Does.Not.Contain("name="));
            else Assert.That(button, Does.Contain("name=\"" + mode + "\""));
        }
    }
}
