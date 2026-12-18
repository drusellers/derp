using DERP.Abstractions.Runtime;
using DERP.EventManagement;
using DERP.RuntimeManagement;

namespace DERP.Web.Widgets.Events;

public sealed record EventEngineStatus(string State, string Label, string Description, DateTimeOffset? LastSeenAt = null, string? LastSeenLabel = null);

public sealed class EventEngineStatusReader(IRuntimeContext runtime, EventWorkerHealth health, EventWorkerOptions options, RuntimeQueries runtimes)
{
    public async Task<EventEngineStatus> Read(CancellationToken ct)
    {
        const string role = "events";
        if (runtime.HasRole(role))
        {
            if (!options.AllowedOperations.Contains("events.workers.run", StringComparer.Ordinal))
                return new("idle", "Idle", "The events role is selected on this host, but the worker does not have its run grant.");
            var status = health.Snapshot;
            return status.State switch
            {
                EventWorkerState.Running => new("running", "Running", "The delivery worker on this host has successfully polled the queue.",
                    status.LastSuccessfulPoll, "Last successful poll"),
                EventWorkerState.PollFailed => new("degraded", "Retrying", "The delivery worker on this host could not poll the queue.",
                    status.LastSuccessfulPoll, "Last successful poll"),
                EventWorkerState.Stopped => new("offline", "Stopped", "The delivery loop is no longer running on this host.",
                    status.LastSuccessfulPoll, "Last successful poll"),
                _ => new("starting", "Starting", "Waiting for the delivery worker on this host to poll the queue.")
            };
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var remote = await runtimes.LatestRoleHeartbeat(role, runtime.InstanceId, budget.Token);
            if (remote is { Available: true })
                return new("observed", "Worker host seen", "A separate events host has a recent heartbeat. This does not verify that its delivery loop is polling.",
                    remote.LastHeartbeatAt, "Last host heartbeat");
            return new("offline", "No current worker heartbeat", "This host does not run the events role, and no separate events host has a current heartbeat.",
                remote?.LastHeartbeatAt, "Last host heartbeat");
        }
        catch (UnauthorizedAccessException)
        { return new("unknown", "Not verified", "This host does not run the events role. Runtime inspection access is required to check separate hosts."); }
        catch (Exception error) when (error is Npgsql.NpgsqlException or TimeoutException ||
            error is InvalidOperationException { InnerException: Npgsql.NpgsqlException or TimeoutException } ||
            error is OperationCanceledException && !ct.IsCancellationRequested)
        { return new("unknown", "Not verified", "Separate event host heartbeats could not be checked."); }
    }
}
