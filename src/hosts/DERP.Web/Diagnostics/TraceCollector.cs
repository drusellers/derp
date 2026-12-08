using System.Diagnostics;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Diagnostics;

/// <summary>Listener lifetime is per host; snapshots never retain Activity or HttpContext.</summary>
public sealed class TraceCollector(TraceStore store) : IHostedService, IDisposable
{
    private ActivityListener? listener;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "DERP.UI" or "DERP.Data" or "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData,
            ActivityStarted = activity =>
            {
                if (FindRoot(activity) is { } root) store.Started(root, activity.SpanId.ToHexString());
            },
            ActivityStopped = activity =>
            {
                if (FindRoot(activity) is { } root)
                    store.Stopped(root, TraceSanitizer.Copy(activity, root == activity.SpanId.ToHexString()));
            }
        };
        ActivitySource.AddActivityListener(listener);
        return Task.CompletedTask;
    }

    public bool Begin(Activity root, string owner, string screen) =>
        store.Begin(root.TraceId.ToHexString(), root.SpanId.ToHexString(), owner, screen);

    private string? FindRoot(Activity activity)
    {
        for (Activity? parent = activity; parent is not null; parent = parent.Parent)
            if (store.Contains(parent.SpanId.ToHexString(), parent.TraceId.ToHexString()))
                return parent.SpanId.ToHexString();
        return null;
    }

    public Task StopAsync(CancellationToken cancellationToken) { Dispose(); return Task.CompletedTask; }
    public void Dispose() { listener?.Dispose(); listener = null; }
}
