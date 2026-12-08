using System.Net;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase("customers", "processes.otc.orientation")]
    [TestCase("vendors", "processes.ptp.orientation")]
    public async Task Instructional_widgets_can_be_configured_hidden_and_saved_while_processes_are_disabled(string kind, string widget)
    {
        var path = (await Master(kind, null, "Instructional layout")).Replace("/edit", "", StringComparison.Ordinal);
        var editor = kind == "customers" ? path + "/layout" : "/ui/screens/purchasing.vendors.detail/records/" + path.Split('/').Last() + "/layout";
        var form = EditorForm(await Get(editor));
        var row = form.Single(field => field.Key.EndsWith(".WidgetKey", StringComparison.Ordinal) && field.Value == widget).Key.Replace(".WidgetKey", "", StringComparison.Ordinal);
        Assert.That(form[row + ".RegionKey"], Is.EqualTo("instructional"));
        form[row + ".ShowObjectives"] = "false";
        form[row + ".IsVisible"] = "false";
        using (var saved = await EditorPost(editor, form))
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await saved.Content.ReadAsStringAsync());
        Assert.That(await Get(path), Does.Not.Contain("data-widget-key=\"" + widget + "\""));

        form = EditorForm(await Get(editor));
        Assert.That(form[row + ".ShowObjectives"], Is.EqualTo("false"));
        form[row + ".IsVisible"] = "true";
        using (var saved = await EditorPost(editor, form)) Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Get(path), Does.Contain("data-widget-key=\"" + widget + "\"")
            .And.Not.Contain("Separate commercial commitments, physical movements and financial settlement."));

        await using var independent = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Processes:Enabled"] = "false" })));
        client.Dispose();
        client = independent.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await Get(path);
        Assert.That(html, Does.Not.Contain("data-region-key=\"instructional\"").And.Not.Contain("data-widget-key=\"" + widget + "\""));
        form = EditorForm(await Get(editor));
        Assert.That(form[row + ".ConfigurationValid"], Is.EqualTo("true").IgnoreCase);
        Assert.That(form[row + ".ShowObjectives"], Is.EqualTo("false"));
        using (var saved = await EditorPost(editor, form))
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await saved.Content.ReadAsStringAsync());
    }
}
