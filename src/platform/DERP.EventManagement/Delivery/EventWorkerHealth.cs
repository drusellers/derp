namespace DERP.EventManagement;

public enum EventWorkerState { NotStarted, Starting, Running, PollFailed, Stopped }
public sealed record EventWorkerStatus(EventWorkerState State, DateTimeOffset? LastSuccessfulPoll);

/// <summary>Evidence from continuous delivery in this process, not from HTTP requests or one-off CLI drains.</summary>
public sealed class EventWorkerHealth
{
    private EventWorkerStatus status = new(EventWorkerState.NotStarted, null);

    public EventWorkerStatus Snapshot => Volatile.Read(ref status);
    internal void Starting() => Publish(new(EventWorkerState.Starting, null));
    internal void Polled() => Publish(new(EventWorkerState.Running, DateTimeOffset.UtcNow));
    internal void PollFailed() => Publish(Snapshot with { State = EventWorkerState.PollFailed });
    internal void Stopped() => Publish(Snapshot with { State = EventWorkerState.Stopped });

    private void Publish(EventWorkerStatus value) => Volatile.Write(ref status, value);
}
