namespace DERP.EventManagement;

public sealed record EventDrainRequest(int MaxDeliveries = 100, int MaxSeconds = 60);
public sealed record EventDrainResult(int Claimed, int Completed, int Failed, int Cancelled, int LeaseLost, int Recovered, long? RemainingDue, string StopReason);

/// <summary>One bounded cycle shared by the CLI and continuous Worker/Web hosting. No FIFO or exactly-once promise.</summary>
public sealed class EventDispatcher(EventRegistry registry, EventDeliveryQueue queue, EventConsumerExecutor executor, EventWorkerOptions options)
{
    public Task<EventDrainResult> Drain(EventDrainRequest request, CancellationToken ct = default) =>
        DrainCore(request, null, ct);

    internal Task<EventDrainResult> DrainHosted(EventDrainRequest request, EventWorkerHealth? health, CancellationToken ct) =>
        DrainCore(request, health, ct);

    private async Task<EventDrainResult> DrainCore(EventDrainRequest request, EventWorkerHealth? health, CancellationToken ct)
    {
        if (request.MaxDeliveries is < 1 or > 10000 || request.MaxSeconds is < 1 or > 1800) throw new ArgumentException("Drain bounds: 1–10000 deliveries and 1–1800 seconds.");
        await executor.RequireWorker(ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(request.MaxSeconds));
        var claimed = 0; var completed = 0; var failed = 0; var cancelled = 0; var lost = 0; var recovered = 0; var reason = "limit";
        var workerId = options.ActorId[..Math.Min(150, options.ActorId.Length)] + ":" + Guid.NewGuid().ToString("N");
        var keys = registry.Subscriptions.Select(s => s.Key).ToArray();
        try
        {
            while (claimed < request.MaxDeliveries)
            {
                recovered += await queue.RecoverExpired(100, deadline.Token);
                var leases = await queue.Claim(workerId, keys, Math.Min(options.Concurrency, request.MaxDeliveries - claimed), deadline.Token);
                health?.Polled();
                if (leases.Count == 0) { reason = "empty"; break; }
                claimed += leases.Count;
                foreach (var outcome in await Task.WhenAll(leases.Select(l => executor.Execute(l, deadline.Token))))
                    switch (outcome)
                    {
                        case EventExecutionOutcome.Completed: completed++; break;
                        case EventExecutionOutcome.Failed: failed++; break;
                        case EventExecutionOutcome.Cancelled: cancelled++; break;
                        case EventExecutionOutcome.LeaseLost: lost++; break;
                    }
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
        if (deadline.IsCancellationRequested) reason = ct.IsCancellationRequested ? "cancelled" : "deadline";
        long? remaining = null;
        try
        {
            using var summary = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            remaining = await queue.RemainingDue(keys, summary.Token);
        }
        catch (Exception) { /* Explicitly unknown if the bounded observation cannot be obtained. */ }
        return new(claimed, completed, failed, cancelled, lost, recovered, remaining, reason);
    }
}
