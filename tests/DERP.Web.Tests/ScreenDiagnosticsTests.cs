using DERP.Web.Widgets.Customers;
using System.Diagnostics;
using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using Microsoft.Extensions.Options;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class ScreenDiagnosticsTests
{
    [Test]
    public async Task Collector_includes_request_root_started_before_selection_and_excludes_other_requests()
    {
        using var store = new TraceStore(Options.Create(new DiagnosticOptions()), TimeProvider.System);
        using var collector = new TraceCollector(store);
        await collector.StartAsync(default);
        using var server = new ActivitySource("Microsoft.AspNetCore");
        using var request = server.StartActivity("Microsoft.AspNetCore.Hosting.HttpRequestIn")!;
        Assert.That(collector.Begin(request, "owner", CustomerScreens.Detail), Is.True);
        using (var screen = UiDiagnostics.Start("screen.execute", CustomerScreens.Detail))
        {
            using (UiDiagnostics.Start("context.resolve", CustomerScreens.Detail))
            using (UiDiagnostics.Start("db.customer.get", CustomerScreens.Detail)) { }
        }
        Assert.That(store.Read(request.TraceId.ToHexString(), "owner")!.Completed, Is.False);
        request.Stop();
        var trace = store.Read(request.TraceId.ToHexString(), "owner")!;
        Assert.That(trace.Completed, Is.True);
        Assert.That(trace.Spans.Select(s => s.Name), Is.EquivalentTo(new[] { "HTTP request", "screen.execute", "context.resolve", "db.customer.get" }));
        var screenSpan = trace.Spans.Single(s => s.Name == "screen.execute");
        Assert.That(screenSpan.ParentSpanId, Is.EqualTo(request.SpanId.ToHexString()));
        using var other = server.StartActivity("another request");
        other?.Stop();
        Assert.That(store.Read(request.TraceId.ToHexString(), "owner")!.Spans, Has.Count.EqualTo(4));
        await collector.StopAsync(default);
    }

    [Test]
    public async Task Siblings_sharing_incoming_trace_id_do_not_join_or_cross_host_boundaries()
    {
        using var store = new TraceStore(Options.Create(new DiagnosticOptions()), TimeProvider.System);
        using var otherStore = new TraceStore(Options.Create(new DiagnosticOptions()), TimeProvider.System);
        using var collector = new TraceCollector(store);
        using var otherCollector = new TraceCollector(otherStore);
        await collector.StartAsync(default);
        await otherCollector.StartAsync(default);
        using var server = new ActivitySource("Microsoft.AspNetCore");
        var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        using var a = server.StartActivity("request", ActivityKind.Server, parent)!;
        collector.Begin(a, "alice", "screen");
        a.Stop();
        using var b = server.StartActivity("request", ActivityKind.Server, parent)!;
        collector.Begin(b, "bob", "screen");
        using (UiDiagnostics.Start("screen.execute")) { }
        b.Stop();
        Assert.That(store.Read(a.TraceId.ToHexString(), "alice")!.Spans, Has.Count.EqualTo(1));
        Assert.That(store.Read(b.TraceId.ToHexString(), "bob")!.Spans, Has.Count.EqualTo(2));
        Assert.That(otherStore.Read(a.TraceId.ToHexString(), "alice"), Is.Null);
    }

    [Test]
    public void Failure_tags_do_not_include_exception_text()
    {
        using var activity = new Activity("screen.execute").Start();
        UiDiagnostics.Failed(activity, new OperationCanceledException("secret"));
        Assert.That(activity.GetTagItem("error.code"), Is.EqualTo("cancelled"));
        Assert.That(activity.StatusDescription, Is.Null);
        Assert.That(new ScreenAttribute(CustomerScreens.Detail).Key, Is.EqualTo("sales.customers.detail"));
    }
}
