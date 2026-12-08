using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Web.Diagnostics;
using DERP.Web.Processes;
using DERP.Web.TagHelpers;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Web.Tests;

public sealed class InstructionalCompositionTests
{
    private sealed record Context(Customer Customer) : ICustomerContext;
    private sealed record Model(string Title);
    private sealed class Loader : IWidgetLoader<ICustomerContext, Model>
    {
        public int Reads;
        public Task<Model> LoadAsync(ICustomerContext context, CancellationToken ct) { Reads++; return Task.FromResult(new Model("Lesson")); }
    }
    private sealed class Authorizer : IOperationAuthorizer
    {
        public int Calls;
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult(true); }
    }
    private static WidgetDefinition Definition(string key, string process, Func<ICustomerContext, bool> applies) =>
        WidgetDefinition.Create<ICustomerContext, Model, Loader>(key, "Orientation", "processes." + process,
            "/Views/Processes/_Orientation.cshtml", "ReadCustomer", ["instructional"], c => c.Customer.Id,
            "processes", processKey: process, applicable: applies);

    [TestCase(false, true, "FeatureDisabled", 0)]
    [TestCase(true, false, "NotApplicable", 0)]
    [TestCase(true, true, "Included", 2)]
    public async Task Multiple_process_contributions_are_gated_before_loading_and_are_diagnosable(bool enabled, bool applies, string code, int expectedReads)
    {
        var applicabilityCalls = 0;
        bool Applies(ICustomerContext context) { applicabilityCalls++; return applies; }
        var definitions = new[] { Definition("processes.a.lesson", "a", Applies), Definition("processes.b.lesson", "b", Applies) };
        var registry = new WidgetRegistry(definitions, definitions.Select(d => new DefaultWidgetPlacement("test.screen", "instructional", d.Key)),
            [new("test.screen", ["instructional", "main"])]);
        var loader = new Loader();
        using var services = new ServiceCollection().AddSingleton(loader).BuildServiceProvider();
        var authorizer = new Authorizer();
        var snapshots = new ConcurrentBag<TraceSpan>();
        using var parent = new Activity("instructional.request").Start();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "DERP.UI",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => { if (activity.TraceId == parent.TraceId) snapshots.Add(TraceSanitizer.Copy(activity, false)); }
        };
        ActivitySource.AddActivityListener(listener);
        var composer = new ScreenComposer(registry, authorizer, services,
            new ProcessUiFeatures(new CodeUiFeatures([]), new(enabled)));
        var screen = await composer.ComposeAsync("test.screen", new Context(new("C-001", "Customer")), default);
        Assert.That(loader.Reads, Is.EqualTo(expectedReads));
        Assert.That(authorizer.Calls, Is.EqualTo(expectedReads));
        Assert.That(applicabilityCalls, Is.EqualTo(enabled ? 2 : 0));
        Assert.That(screen.Regions.Values.Sum(w => w.Count), Is.EqualTo(expectedReads));
        var trace = new TraceSnapshot(parent.TraceId.ToHexString(), parent.SpanId.ToHexString(), "test.screen", true, false, snapshots.ToArray());
        Assert.That(trace.Decisions.Select(d => d.Code), Is.All.EqualTo(code));
        Assert.That(trace.Decisions.Select(d => d.ProcessKey), Is.EquivalentTo(new[] { "a", "b" }));
        Assert.That(snapshots.Count(s => s.Name == "widget.applicability"), Is.EqualTo(enabled ? 2 : 0));
    }

    [Test]
    public async Task Empty_instructional_region_emits_no_markup_or_spacing()
    {
        var http = new DefaultHttpContext();
        var region = new ScreenRegionTagHelper(null!) { Name = "instructional", ViewContext = new ViewContext { HttpContext = http } };
        var output = new TagHelperOutput("screen-region", new(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent().SetContent("  ")));
        await region.ProcessAsync(new TagHelperContext(new(), new Dictionary<object, object>(), "empty"), output);
        Assert.That(output.TagName, Is.Null);
        Assert.That(output.Content.IsEmptyOrWhiteSpace, Is.True);
    }

    [TestCase(false, "Guided", false)]
    [TestCase(true, "Independent", false)]
    [TestCase(true, "Assisted", true)]
    [TestCase(true, "Guided", true)]
    public async Task Discovery_and_navigation_follow_presentation_only_switch(bool enabled, string mode, bool visible)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["Processes:Enabled"] = enabled.ToString(), ["Processes:LearningMode"] = mode,
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/processes");
        Assert.That(response.StatusCode, Is.EqualTo(visible ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        var documentation = await client.GetStringAsync("/documentation/modules");
        Assert.That(documentation.Contains("href=\"/processes\"", StringComparison.Ordinal), Is.EqualTo(visible));
        Assert.That(documentation.Contains("/js/process-drawer.js", StringComparison.Ordinal), Is.EqualTo(visible));
        if (visible)
        {
            var html = await response.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("Order to Cash").And.Contain("Procure to Pay").And.Contain("Vendor expense bills"));
            Assert.That(html, Does.Contain("--process-rows: 1").And.Contain("--process-columns: 4"));
            Assert.That(html, Does.Not.Contain("aria-current=\"step\""), "Viewing a map is neither a current step nor business completion.");
        }
    }
}
