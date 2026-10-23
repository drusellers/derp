using DERP.Abstractions;
using DERP.Web.Pages;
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

public sealed class RecordedHistoryTests
{
    [Test]
    public void Reads_retained_steps_and_preserves_unknown_or_invalid_raw_trace()
    {
        var entry = Entry("""{"Outcome":"Blocked","Steps":[{"Id":"permission","State":1,"Explanation":"Denied"}]}""");
        Assert.That(entry.Steps().Single().State, Is.EqualTo(DecisionState.Failed));
        Assert.That(Entry("legacy trace").Steps(), Is.Empty);
        Assert.That(Entry("null").Steps(), Is.Empty);
    }

    [Test]
    public async Task Trace_renders_native_disclosures_encoded_evidence_and_explicit_step_states()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var action = new ActionContext(new DefaultHttpContext { RequestServices = services },
            new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>()
            .GetView(null, "/Pages/Shared/_RecordedHistory.cshtml", false);
        Assert.That(view.Success, Is.True);
        var data = new ViewDataDictionary<IReadOnlyList<RecordedHistoryEntry>>(
            new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = [Entry("""{"Outcome":"Blocked","Steps":[{"Id":"permission","State":1,"Explanation":"<script>denied</script>"}]}""")]
        };
        using var writer = new StringWriter();
        await view.View.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()),
            writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("class=\"history-trace\""));
            Assert.That(html, Does.Contain("<details class=\"trace-entry\">"));
            Assert.That(html, Does.Contain("data-state=\"failed\"").And.Contain("Failed"));
            Assert.That(html, Does.Contain("&lt;script&gt;denied&lt;/script&gt;"));
            Assert.That(html, Does.Contain("Recorded evidence").And.Contain("Raw decision trace"));
            Assert.That(html, Does.Not.Contain("<script>").And.Not.Contain("<form"));
        });
    }

    private static RecordedHistoryEntry Entry(string trace) => new(
        DateTimeOffset.Parse("2026-10-22T12:00:00Z"), "Accept", "Blocked", "web-dev", 1,
        "Draft", "Draft", trace, "<evidence>");
}
