using System.Collections.Concurrent;
using System.Diagnostics;
using DERP.Abstractions;
using DERP.Customers;
using DERP.Web.Diagnostics;
using DERP.Web.Models.Customers;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class ScreenCompositionTests
{
    private sealed record AlternateCustomerContext(Customer Customer) : ICustomerContext;
    private sealed record TestModel(string Value);
    private sealed class Loader : IWidgetLoader<ICustomerContext, TestModel>
    {
        public int Loads;
        public bool Fail;
        public List<Guid> Seen = [];
        public Task<TestModel> LoadAsync(ICustomerContext context, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Loads++;
            Seen.Add(context.Customer.Id);
            if (Fail) throw new InvalidOperationException("sensitive contents");
            return Task.FromResult(new TestModel(context.Customer.Number));
        }
    }
    private sealed class Authorizer(bool allowed = true) : IOperationAuthorizer
    {
        public List<(string, Guid)> Calls = [];
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default)
        {
            Calls.Add((operation, resourceId));
            return Task.FromResult(allowed);
        }
    }
    private static WidgetDefinition Definition(string key = "test.details", string permission = "ReadCustomer", string? feature = null) =>
        WidgetDefinition.Create<ICustomerContext, TestModel, Loader>(key, "Test details", "customers",
            "/Views/Customers/Widgets/_CustomerDetails.cshtml", permission, ["main", "sidebar"], c => c.Customer.Id, requiredFeature: feature);
    private static DefaultWidgetPlacement Placement(string key = "test.details", int order = 0) => new("test.screen", "main", key, order);
    private static Customer Customer() => new("C-001", "Customer");

    [Test]
    public async Task Capabilities_work_across_screens_and_default_order_is_deterministic()
    {
        var loader = new Loader();
        using var services = new ServiceCollection().AddSingleton(loader).BuildServiceProvider();
        var definitions = new List<WidgetDefinition> { Definition("test.b"), Definition("test.a") };
        var placements = new List<DefaultWidgetPlacement> { Placement("test.b", 2), Placement("test.a", 1) };
        var registry = new WidgetRegistry(definitions, placements);
        definitions.Clear(); placements.Clear(); // Mutating registration inputs cannot change the startup snapshot.
        var authorizer = new Authorizer();
        var composer = new ScreenComposer(registry, authorizer, services);
        var customer = Customer();
        var result = await composer.ComposeAsync("test.screen", new AlternateCustomerContext(customer), default);
        Assert.That(result.Regions["main"].Select(w => w.Key), Is.EqualTo(new[] { "test.a", "test.b" }));
        Assert.That(loader.Loads, Is.EqualTo(2));
        Assert.That(loader.Seen, Is.All.EqualTo(customer.Id));
        Assert.That(authorizer.Calls, Is.All.EqualTo(("ReadCustomer", customer.Id)));
        Assert.That(result.Regions["main"].Select(w => w.Model), Is.All.TypeOf<TestModel>());
        Assert.That(registry.ForScreen("conventional.page"), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Denied_or_incompatible_widgets_never_construct_or_load_their_data_loader(bool incompatible)
    {
        var constructed = 0;
        using var services = new ServiceCollection().AddScoped(_ => { constructed++; return new Loader(); }).BuildServiceProvider();
        using var scope = services.CreateScope();
        var authorizer = new Authorizer(false);
        var composer = new ScreenComposer(new WidgetRegistry([Definition()], [Placement()]), authorizer, scope.ServiceProvider);
        var result = await composer.ComposeAsync("test.screen",
            incompatible ? new object() : new CustomerScreenContext(Customer()), default);
        Assert.That(result.Regions, Is.Empty);
        Assert.That(constructed, Is.Zero);
        Assert.That(authorizer.Calls.Count, Is.EqualTo(incompatible ? 0 : 1));
    }

    [Test]
    public void Invalid_code_definitions_and_placements_fail_at_startup()
    {
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([Definition(), Definition()], []));
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([Definition(permission: "")], []));
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([Definition()], [Placement("missing.widget")]));
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([Definition()], [new("test.screen", "footer", "test.details")]));
        Assert.Throws<ArgumentException>(() => new WidgetRegistry([Definition("bad key")], []));
        Assert.That(new WidgetRegistry([], []).ForScreen("anything"), Is.Empty);
    }

    [Test]
    public async Task Composition_has_safe_named_spans_and_cancellation_is_not_swallowed()
    {
        var snapshots = new ConcurrentBag<TraceSpan>();
        using var parent = new Activity("test.request").Start();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "DERP.UI",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == parent.TraceId) snapshots.Add(TraceSanitizer.Copy(activity, false));
            }
        };
        ActivitySource.AddActivityListener(listener);
        var loader = new Loader();
        using var services = new ServiceCollection().AddSingleton(loader).BuildServiceProvider();
        var composer = new ScreenComposer(new WidgetRegistry([Definition()], [Placement()]), new Authorizer(), services);
        await composer.ComposeAsync("test.screen", new CustomerScreenContext(Customer()), default);
        Assert.That(snapshots.Select(s => s.Name), Is.EquivalentTo(new[] { "screen.compose", "layout.resolve", "widget.discover", "widget.authorize", "widget.load" }));
        var composition = snapshots.Single(s => s.Name == "screen.compose");
        Assert.That(snapshots.Where(s => s.Name.StartsWith("widget.")).Select(s => s.ParentSpanId), Is.All.EqualTo(composition.SpanId));
        Assert.That(snapshots.Single(s => s.Name == "widget.load").Tags["widget.key"], Is.EqualTo("test.details"));
        Assert.That(snapshots.Single(s => s.Name == "widget.authorize").Tags["decision.code"], Is.EqualTo("Included"));

        loader.Fail = true;
        Assert.ThrowsAsync<InvalidOperationException>(() => composer.ComposeAsync("test.screen", new CustomerScreenContext(Customer()), default));
        Assert.That(snapshots.Any(s => s.Name == "widget.load" && s.Status == "Error" && Equals(s.Tags["error.code"], "failed")), Is.True);
        Assert.That(snapshots.Any(s => s.Name == "screen.compose" && s.Events.Any(e => Equals(e.Tags.GetValueOrDefault("decision.code"), "Failed"))), Is.True);
        Assert.That(global::System.Text.Json.JsonSerializer.Serialize(snapshots), Does.Not.Contain("sensitive contents"));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(() => composer.ComposeAsync("test.screen", new CustomerScreenContext(Customer()), cancelled.Token));
    }

    [TestCase(false, true, 200, false)]
    [TestCase(true, false, 200, false)]
    [TestCase(true, true, 403, false)]
    [TestCase(true, true, 200, true)]
    public async Task Composition_filter_leaves_conventional_error_and_non_view_results_alone(bool metadata, bool defaults, int status, bool json)
    {
        var registry = new WidgetRegistry([Definition()], defaults ? [Placement()] : []);
        using var services = new ServiceCollection().BuildServiceProvider(); // No loader: composing would fail.
        var composer = new ScreenComposer(registry, new Authorizer(), services);
        var http = new DefaultHttpContext();
        if (metadata) http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            new EndpointMetadataCollection(new ScreenAttribute("test.screen")), "test"));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var executing = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object());
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = new CustomerScreenContext(Customer())
        };
        var executed = new ActionExecutedContext(action, [], executing.Controller)
        {
            Result = json ? new JsonResult(new { }) : new ViewResult { ViewData = data, StatusCode = status }
        };
        await new ScreenCompositionFilter(registry, composer).OnActionExecutionAsync(executing, () => Task.FromResult(executed));
        Assert.That(http.Features.Get<ComposedScreen>(), Is.Null);
    }

    [Test]
    public async Task Code_features_are_immutable_and_disabled_features_skip_authorization_and_emit_bounded_decisions()
    {
        var registrations = new List<UiFeature> { new("ar", false) };
        var features = new CodeUiFeatures(registrations);
        registrations.Clear();
        Assert.That(features.IsEnabled("ar"), Is.False);
        Assert.That(features.IsEnabled("unknown"), Is.False);
        Assert.Throws<ArgumentException>(() => new CodeUiFeatures([new("ar"), new("ar")]));
        var snapshots = new ConcurrentBag<TraceSpan>();
        using var parent = new Activity("test.request").Start();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "DERP.UI",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = a => { if (a.TraceId == parent.TraceId) snapshots.Add(TraceSanitizer.Copy(a, false)); }
        };
        ActivitySource.AddActivityListener(listener);
        using var services = new ServiceCollection().BuildServiceProvider();
        var authorizer = new Authorizer();
        var registry = new WidgetRegistry([Definition(feature: "ar")], Enumerable.Repeat(Placement(), 140));
        var result = await new ScreenComposer(registry, authorizer, services, features)
            .ComposeAsync("test.screen", new CustomerScreenContext(Customer()), default);
        Assert.That(result.Regions, Is.Empty);
        Assert.That(authorizer.Calls, Is.Empty);
        var trace = new TraceSnapshot(parent.TraceId.ToHexString(), parent.SpanId.ToHexString(), "test.screen", true, false, snapshots.ToArray());
        Assert.That(trace.Decisions, Has.Count.EqualTo(128));
        Assert.That(trace.Decisions.Select(d => d.Code), Is.All.EqualTo("FeatureDisabled"));
        Assert.That(trace.Decisions.Select(d => d.PlacementIndex), Is.EqualTo(Enumerable.Range(1, 128)));
        Assert.That(trace.DecisionsTruncated, Is.True);
    }

    [Test]
    public async Task Permission_denial_and_context_mismatch_are_explainable_without_loading()
    {
        var decisions = new ConcurrentBag<string>();
        using var parent = new Activity("test.request").Start();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "DERP.UI",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == parent.TraceId && activity.GetTagItem("decision.code") is string code) decisions.Add(code);
            }
        };
        ActivitySource.AddActivityListener(listener);
        using var services = new ServiceCollection().BuildServiceProvider(); // Deliberately no loader registered.
        var composer = new ScreenComposer(new WidgetRegistry([Definition()], [Placement()]), new Authorizer(false), services);
        await composer.ComposeAsync("test.screen", new CustomerScreenContext(Customer()), default);
        await composer.ComposeAsync("test.screen", new object(), default);
        Assert.That(decisions, Does.Contain("PermissionDenied").And.Contain("ContextMismatch"));
    }
}
