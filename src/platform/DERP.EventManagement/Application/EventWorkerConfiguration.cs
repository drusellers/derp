using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace DERP.EventManagement;

public sealed record EventWorkerConfigurationSnapshot(bool WebHostingEnabled, EventWorkerOptions Options);
public sealed record EventWorkerBounds(int Concurrency, int PollMilliseconds, int HandlerTimeoutSeconds, int RetryBaseMilliseconds, int RetryMaxMilliseconds);
public sealed record EventWorkerPolicyCheck(bool Matches, string Explanation, string Target);

/// <summary>Owner validation shared by runtime bootstrap and read-only FDD prerequisite checks. Never grants from essays or actor labels.</summary>
public static class EventWorkerConfiguration
{
    public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly(new[] { "Events:Worker:Enabled", "Events:Worker:ActorId", "Events:Worker:Concurrency",
        "Events:Worker:PollInterval", "Events:Worker:HandlerTimeout", "Events:Worker:RetryBaseDelay", "Events:Worker:RetryMaxDelay", "DERP_EVENTS_WORKER_ACTOR", "DERP_EVENTS_WORKER_OPERATIONS" }
        .Concat(Enumerable.Range(0, 32).Select(i => "Events:Worker:AllowedOperations:" + i)).ToArray());
    public static EventWorkerConfigurationSnapshot Read(IConfiguration configuration)
    {
        var options = configuration.GetSection("Events:Worker").Get<EventWorkerOptions>() ?? new();
        options = options with
        {
            ActorId = configuration["DERP_EVENTS_WORKER_ACTOR"] ?? options.ActorId,
            AllowedOperations = configuration["DERP_EVENTS_WORKER_OPERATIONS"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? options.AllowedOperations
        };
        options.Validate(); return new(configuration.GetValue<bool>("Events:Worker:Enabled"), options);
    }
    public static EventWorkerPolicyCheck Check(string binding, JsonElement answer, EventWorkerConfigurationSnapshot current)
    {
        var options = current.Options; var grants = options.AllowedOperations.ToHashSet(StringComparer.Ordinal);
        var enabled = grants.Contains("events.workers.run");
        bool matches; string target;
        switch (binding)
        {
            case "event-worker-enabled":
                var desired = answer.GetBoolean(); matches = desired ? enabled : grants.Count == 0 && !current.WebHostingEnabled;
                target = "Events:Worker:Enabled + Events:Worker:AllowedOperations:* / DERP_EVENTS_WORKER_OPERATIONS"; break;
            case "event-worker-hosting":
                var hosting = answer.GetString(); matches = hosting == "worker" ? !current.WebHostingEnabled : hosting is "web" or "both" && current.WebHostingEnabled;
                target = "Events:Worker:Enabled"; break;
            case "event-worker-actor": matches = answer.GetString() == options.ActorId; target = "Events:Worker:ActorId / DERP_EVENTS_WORKER_ACTOR"; break;
            case "event-worker-consumers": matches = answer.GetString() == "stock-planning" && grants.SetEquals(new[] { "events.workers.run", "RecordProposalStockChange" }); target = "Events:Worker:AllowedOperations:* / DERP_EVENTS_WORKER_OPERATIONS"; break;
            case "event-worker-bounds":
                if (answer.ValueKind != JsonValueKind.Array || answer.GetArrayLength() != 1) throw new ArgumentException("Supply exactly one typed worker-bounds object.");
                var bounds = answer[0].Deserialize<EventWorkerBounds>(DERP.Abstractions.Events.EventJson.Options) ?? throw new ArgumentException("Worker bounds are required.");
                (options with { Concurrency = bounds.Concurrency, PollInterval = TimeSpan.FromMilliseconds(bounds.PollMilliseconds), HandlerTimeout = TimeSpan.FromSeconds(bounds.HandlerTimeoutSeconds),
                    RetryBaseDelay = TimeSpan.FromMilliseconds(bounds.RetryBaseMilliseconds), RetryMaxDelay = TimeSpan.FromMilliseconds(bounds.RetryMaxMilliseconds) }).Validate();
                matches = bounds == new EventWorkerBounds(options.Concurrency, checked((int)options.PollInterval.TotalMilliseconds), checked((int)options.HandlerTimeout.TotalSeconds),
                    checked((int)options.RetryBaseDelay.TotalMilliseconds), checked((int)options.RetryMaxDelay.TotalMilliseconds));
                target = "Events:Worker:Concurrency, PollInterval, HandlerTimeout, RetryBaseDelay, RetryMaxDelay"; break;
            default: throw new ArgumentException("Unknown Event Management policy binding.");
        }
        return new(matches, matches ? "Stored database values/defaults match owner validation. No settings/grants/processes are changed; environment/CLI overrides and live readiness still require operator verification."
            : "Stored values/defaults do not match the reviewed decision. Configure the exact supported deployment settings, then refresh this plan. No automatic privilege grant or runtime activation.", target);
    }
}
