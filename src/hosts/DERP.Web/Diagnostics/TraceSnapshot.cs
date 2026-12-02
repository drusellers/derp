using System.Collections.ObjectModel;
using System.Diagnostics;

namespace DERP.Web.Diagnostics;

public sealed record TraceEvent(string Name, DateTimeOffset Timestamp, IReadOnlyDictionary<string, object?> Tags);
public sealed record TraceSpan(string TraceId, string SpanId, string? ParentSpanId, string Name,
    DateTime StartTimeUtc, double DurationMs, IReadOnlyDictionary<string, object?> Tags,
    string Status, IReadOnlyList<TraceEvent> Events);
public sealed record TraceSnapshot(string TraceId, string RootSpanId, string ScreenKey, bool Completed,
    bool Truncated, IReadOnlyList<TraceSpan> Spans);

public static class TraceSanitizer
{
    private static readonly HashSet<string> Names =
        ["screen.execute", "screen.resolve", "context.resolve", "db.customer.get", "screen.render"];
    private static readonly HashSet<string> TagNames =
        ["screen.key", "http.response.status_code", "error.code", "decision.code"];
    private static readonly HashSet<string> EventNames = ["diagnostic.warning"];

    public static TraceSpan Copy(Activity activity, bool requestRoot)
    {
        var events = activity.Events.Where(e => EventNames.Contains(e.Name)).Take(16)
            .Select(e => new TraceEvent(e.Name, e.Timestamp, Tags(e.Tags))).ToArray();
        return new(activity.TraceId.ToHexString(), activity.SpanId.ToHexString(),
            activity.ParentSpanId == default ? null : activity.ParentSpanId.ToHexString(),
            requestRoot ? "HTTP request" : Names.Contains(activity.OperationName) ? activity.OperationName : "operation",
            activity.StartTimeUtc, Math.Max(0, activity.Duration.TotalMilliseconds), Tags(activity.TagObjects),
            activity.Status.ToString(), Array.AsReadOnly(events));
    }

    private static IReadOnlyDictionary<string, object?> Tags(IEnumerable<KeyValuePair<string, object?>> tags)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (key, value) in tags)
        {
            if (result.Count == 16) break;
            if (!TagNames.Contains(key)) continue;
            if (value is string text) result[key] = text[..Math.Min(text.Length, 160)];
            else if (value is int or long or bool || value is double number && double.IsFinite(number)) result[key] = value;
        }
        return new ReadOnlyDictionary<string, object?>(result);
    }
}
