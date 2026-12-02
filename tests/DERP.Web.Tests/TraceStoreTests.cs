using System.Collections.ObjectModel;
using System.Diagnostics;
using DERP.Web.Diagnostics;
using Microsoft.Extensions.Options;

namespace DERP.Web.Tests;

public sealed class TraceStoreTests
{
    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static TraceSpan Span(string id, string trace = "trace") => new(trace, id, null, "operation",
        DateTime.UtcNow, 1, new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>()),
        "Unset", Array.AsReadOnly(Array.Empty<TraceEvent>()));

    [Test]
    public void Completion_waits_for_root_and_children_and_snapshots_are_detached()
    {
        using var store = new TraceStore(Options.Create(new DiagnosticOptions()), new Clock());
        store.Begin("trace", "root", "alice", "screen");
        store.Started("root", "child");
        Assert.That(store.Read("trace", "bob"), Is.Null);
        var before = store.Read("trace", "alice")!;
        store.Stopped("root", Span("root"));
        Assert.That(store.Read("trace", "alice")!.Completed, Is.False);
        store.Stopped("root", Span("child"));
        Assert.That(store.Read("trace", "alice")!.Completed, Is.True);
        Assert.That(before.Spans, Is.Empty);
        store.Started("root", "late");
        Assert.That(store.Read("trace", "alice")!.Completed, Is.False);
        store.Stopped("root", Span("late"));
        Assert.That(store.Read("trace", "alice")!.Completed, Is.True);
        Assert.That(store.Begin("trace", "root", "bob", "screen"), Is.False);
    }

    [Test]
    public void Capacity_span_limit_expiry_and_ambiguous_trace_ids_fail_closed()
    {
        var clock = new Clock();
        using var store = new TraceStore(Options.Create(new DiagnosticOptions { MaximumTraces = 2, MaximumSpans = 1 }), clock);
        store.Begin("trace", "a", "owner", "screen");
        store.Started("a", "dropped");
        store.Stopped("a", Span("dropped"));
        store.Stopped("a", Span("a"));
        Assert.That(store.Read("trace", "owner")!.Truncated, Is.True);
        Assert.That(store.Read("trace", "owner")!.Spans, Has.Count.EqualTo(1));
        store.Begin("trace", "b", "other", "screen");
        Assert.That(store.Read("trace", "other")!.RootSpanId, Is.EqualTo("b"));
        clock.Now += TimeSpan.FromSeconds(1);
        store.Begin("third", "c", "owner", "screen"); // evict oldest, including pending
        Assert.That(store.Read("trace", "owner"), Is.Null);
        clock.Now += TimeSpan.FromMinutes(5);
        Assert.That(store.Read("third", "owner"), Is.Null);
        store.Begin("same", "d", "owner", "screen");
        store.Begin("same", "e", "owner", "screen");
        Assert.That(store.Read("same", "owner"), Is.Null);
    }

    [Test]
    public void Concurrent_capture_and_read_remain_bounded()
    {
        using var store = new TraceStore(Options.Create(new DiagnosticOptions { MaximumSpans = 25 }), new Clock());
        store.Begin("trace", "root", "owner", "screen");
        Parallel.For(0, 1000, n =>
        {
            var id = n.ToString();
            store.Started("root", id);
            store.Stopped("root", Span(id));
            _ = store.Read("trace", "owner");
        });
        store.Stopped("root", Span("root"));
        var trace = store.Read("trace", "owner")!;
        Assert.That(trace.Completed, Is.True);
        Assert.That(trace.Spans.Count, Is.LessThanOrEqualTo(25));
        Assert.That(trace.Truncated, Is.True);
    }

    [Test]
    public void Sanitizer_copies_only_bounded_safe_metadata()
    {
        using var activity = new Activity("secret-name").Start();
        activity.SetTag("sql.statement", "secret");
        activity.SetTag("customer.email", "secret");
        activity.SetTag("screen.key", new string('s', 1000));
        activity.SetStatus(ActivityStatusCode.Error, "secret exception details");
        for (var i = 0; i < 30; i++)
            activity.AddEvent(new ActivityEvent("diagnostic.warning", tags: new ActivityTagsCollection { ["sql.parameters"] = "secret", ["error.code"] = "failed" }));
        activity.AddEvent(new ActivityEvent("secret event name"));
        activity.Stop();
        var span = TraceSanitizer.Copy(activity, false);
        Assert.That(span.Name, Is.EqualTo("operation"));
        Assert.That(span.Tags.Keys, Is.EquivalentTo(new[] { "screen.key" }));
        Assert.That(((string)span.Tags["screen.key"]!).Length, Is.EqualTo(160));
        Assert.That(span.Events, Has.Count.EqualTo(16));
        Assert.That(span.Events.All(e => !e.Tags.ContainsKey("sql.parameters")), Is.True);
        Assert.That(span.Status, Is.EqualTo("Error"));
    }
}
