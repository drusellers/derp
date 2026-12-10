using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using DERP.Data;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Diagnostics;

public sealed record TraceEvent(string Name, DateTimeOffset Timestamp, IReadOnlyDictionary<string, object?> Tags);
public sealed record TraceSpan(string TraceId, string SpanId, string? ParentSpanId, string Name,
    DateTime StartTimeUtc, double DurationMs, IReadOnlyDictionary<string, object?> Tags,
    string Status, IReadOnlyList<TraceEvent> Events);
public sealed record CompositionDecision(int PlacementIndex, string WidgetKey, string RegionKey, string ModuleKey,
    string? FeatureKey, string Code, string? PlacementId = null, string? ProcessKey = null);
public sealed record TraceSnapshot(string TraceId, string RootSpanId, string ScreenKey, bool Completed,
    bool Truncated, IReadOnlyList<TraceSpan> Spans)
{
    private IReadOnlyDictionary<string, object?>? MetricTags => Spans.FirstOrDefault(s => s.Name == "screen.execute")?.Tags
        ?? Spans.FirstOrDefault(s => s.SpanId == RootSpanId)?.Tags;
    private static string? Value(IReadOnlyDictionary<string, object?>? tags, string key) =>
        tags is not null && tags.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
    private static int Int(IReadOnlyDictionary<string, object?>? tags, string key) =>
        int.TryParse(Value(tags, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static double Number(IReadOnlyDictionary<string, object?>? tags, string key) =>
        double.TryParse(Value(tags, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static bool Flag(IReadOnlyDictionary<string, object?>? tags, string key) =>
        bool.TryParse(Value(tags, key), out var value) && value;

    public SqlRequestSummary? Sql => MetricTags?.ContainsKey("sql.command_count") == true
        ? new(Int(MetricTags, "sql.command_count"), Number(MetricTags, "sql.duration_ms"), Int(MetricTags, "sql.potential_duplicates"),
            Int(MetricTags, "sql.failed_count"), Int(MetricTags, "sql.cancelled_count"), Flag(MetricTags, "sql.truncated"), Int(MetricTags, "sql.incomplete_count")) : null;
    public DataReadSummary? DataReads => MetricTags?.ContainsKey("data.cache_hits") == true
        ? new(Int(MetricTags, "data.cache_hits"), Int(MetricTags, "data.cache_misses"), Flag(MetricTags, "data.cache_limit")) : null;
    private IReadOnlyDictionary<string, object?>? LayoutTags => Spans.FirstOrDefault(s => s.Name == "layout.resolve")?.Tags ?? MetricTags;
    public string? LayoutKey => Value(LayoutTags, "layout.key");
    public string? WorkspaceRole => Value(LayoutTags, "workspace.role");
    public string? LayoutSource => Value(LayoutTags, "layout.source");
    public string? TabKey => Value(LayoutTags, "tab.key");
    public string? LayoutVersion => Value(LayoutTags, "layout.version");
    public bool? LayoutCacheHit => LayoutTags?.ContainsKey("layout.cache_hit") == true ? Flag(LayoutTags, "layout.cache_hit") : null;
    public bool DecisionsTruncated => Truncated && !Spans.Any(s => s.Name == "screen.compose")
        || Spans.Any(s => Flag(s.Tags, "composition.decisions_truncated"))
        || Spans.Sum(s => Int(s.Tags, "composition.decision_count")) > Decisions.Count;
    public IReadOnlyList<CompositionDecision> Decisions => Array.AsReadOnly(Spans.Where(s => s.Name == "screen.compose")
        .SelectMany(s => s.Events).Where(e => e.Name == "composition.decision").Take(128).Select(e =>
        {
            var index = Int(e.Tags, "placement.index");
            var key = Value(e.Tags, "widget.key") ?? "unknown";
            var code = Spans.Any(s => s.Name == "widget.render" && s.Status == "Error" && Int(s.Tags, "placement.index") == index
                && Value(s.Tags, "widget.key") == key) ? "Failed" : Value(e.Tags, "decision.code") ?? "Failed";
            return new CompositionDecision(index, key, Value(e.Tags, "region.key") ?? "unknown",
                Value(e.Tags, "module.key") ?? "unknown", Value(e.Tags, "feature.key"), code, Value(e.Tags, "placement.id"), Value(e.Tags, "process.key"));
        }).ToArray());
}

public static class TraceSanitizer
{
    private static readonly HashSet<string> Names =
        ["screen.execute", "screen.resolve", "context.resolve", "db.customer.get", "screen.render",
            "screen.compose", "layout.resolve", "widget.discover", "widget.applicability", "widget.authorize", "widget.load", "region.render", "widget.render",
            "db.command", "data.read"];
    private static readonly HashSet<string> TagNames =
        ["screen.key", "widget.key", "region.key", "module.key", "process.key", "feature.key", "placement.index", "http.response.status_code", "error.code", "decision.code",
            "layout.key", "layout.version", "layout.cache_hit", "tab.key", "workspace.role", "layout.source", "placement.id", "composition.decision_count", "composition.decisions_truncated", "widget.included_count",
            "db.command.kind", "db.query.fingerprint", "db.duration_ms", "data.query.key", "data.cache_hit",
            "sql.command_count", "sql.duration_ms", "sql.potential_duplicates", "sql.failed_count", "sql.cancelled_count", "sql.truncated", "sql.incomplete_count",
            "data.cache_hits", "data.cache_misses", "data.cache_limit"];

    public static TraceSpan Copy(Activity activity, bool requestRoot)
    {
        var events = activity.Events.Where(e => e.Name == "diagnostic.warning").Take(16)
            .Concat(activity.Events.Where(e => e.Name == "composition.decision").Take(128))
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
            if (result.Count == 20) break;
            if (!TagNames.Contains(key)) continue;
            if (value is string text) result[key] = text[..Math.Min(text.Length, 160)];
            else if (value is int or long or bool || value is double number && double.IsFinite(number)) result[key] = value;
        }
        return new ReadOnlyDictionary<string, object?>(result);
    }
}
