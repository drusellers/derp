using Microsoft.Extensions.Options;

namespace DERP.Web.Diagnostics;

/// <summary>Bounded ephemeral request captures. Distributed trace IDs are not access credentials.</summary>
public sealed class TraceStore : IDisposable
{
    private sealed class Capture(string traceId, string rootId, string owner, string screen, DateTimeOffset created)
    {
        public readonly string TraceId = traceId, RootId = rootId, Owner = owner, Screen = screen;
        public readonly DateTimeOffset Created = created;
        public readonly HashSet<string> Active = [];
        public readonly List<TraceSpan> Spans = [];
        public bool RootStopped, Truncated;
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Capture> captures = [];
    private readonly DiagnosticOptions options;
    private readonly TimeProvider clock;
    private readonly ITimer timer;

    public TraceStore(IOptions<DiagnosticOptions> options, TimeProvider clock)
    {
        this.options = options.Value;
        this.clock = clock;
        timer = clock.CreateTimer(_ => { lock (gate) Expire(); }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    public bool Begin(string traceId, string rootId, string owner, string screen)
    {
        lock (gate)
        {
            Expire();
            if (captures.ContainsKey(rootId)) return false; // Re-execution cannot change ownership.
            while (captures.Count >= options.MaximumTraces)
                captures.Remove(captures.MinBy(x => x.Value.Created).Key);
            var capture = new Capture(traceId, rootId, owner, screen, clock.GetUtcNow());
            capture.Active.Add(rootId); // Reserve a slot for the request root even when truncated.
            captures.Add(rootId, capture);
            return true;
        }
    }

    public bool Contains(string rootId, string traceId)
    {
        lock (gate)
        {
            Expire();
            return captures.TryGetValue(rootId, out var capture) && capture.TraceId == traceId;
        }
    }

    public void Started(string rootId, string spanId)
    {
        lock (gate)
        {
            Expire();
            if (!captures.TryGetValue(rootId, out var capture)) return;
            if (capture.Active.Contains(spanId)) return;
            if (capture.Spans.Count + capture.Active.Count >= options.MaximumSpans) { capture.Truncated = true; return; }
            capture.Active.Add(spanId);
        }
    }

    public void Stopped(string rootId, TraceSpan span)
    {
        lock (gate)
        {
            Expire();
            if (!captures.TryGetValue(rootId, out var capture) || capture.TraceId != span.TraceId) return;
            if (!capture.Active.Remove(span.SpanId)) return;
            capture.Spans.Add(span);
            if (span.SpanId == rootId) capture.RootStopped = true;
        }
    }

    public TraceSnapshot? Read(string traceId, string owner)
    {
        lock (gate)
        {
            Expire();
            var matches = captures.Values.Where(c => c.TraceId == traceId && c.Owner == owner).Take(2).ToArray();
            if (matches.Length != 1) return null; // Fail closed on ambiguous incoming trace IDs.
            var c = matches[0];
            return new(c.TraceId, c.RootId, c.Screen, c.RootStopped && c.Active.Count == 0,
                c.Truncated, Array.AsReadOnly(c.Spans.ToArray()));
        }
    }

    private void Expire()
    {
        var cutoff = clock.GetUtcNow() - options.Retention;
        foreach (var key in captures.Where(p => p.Value.Created <= cutoff).Select(p => p.Key).ToArray())
            captures.Remove(key);
    }

    public void Dispose() => timer.Dispose();
}
