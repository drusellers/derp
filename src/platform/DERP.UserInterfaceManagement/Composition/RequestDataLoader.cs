using DERP.Abstractions;

namespace DERP.UserInterfaceManagement;

public sealed record DataReadSummary(int Hits, int Misses, bool CapacityExceeded);

/// <summary>Request-only DTO reads. Complete immutable argument keys and every-call authorization are required.</summary>
public sealed class RequestDataLoader(IOperationAuthorizer authorizer)
{
    private sealed record Key(string Query, Type ArgumentType, object Arguments, Type ResultType, string Permission, Guid ResourceId);
    private readonly Dictionary<Key, object> results = [];
    private readonly SemaphoreSlim serial = new(1);
    private readonly AsyncLocal<bool> inside = new();
    private int hits, misses, capacityExceeded;

    public async Task<TResult> GetAsync<TArguments, TResult>(string query, TArguments arguments, string permission,
        Guid resourceId, Func<CancellationToken, Task<TResult>> load, CancellationToken ct)
        where TArguments : notnull where TResult : class
    {
        WidgetRegistry.RequireKey(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        if (inside.Value) throw new InvalidOperationException("Read factories must not reenter the request data loader.");
        using var activity = UiDiagnostics.Start("data.read")?.SetTag("data.query.key", query);
        var acquired = false;
        try
        {
            await serial.WaitAsync(ct);
            acquired = true;
            inside.Value = true;
            ct.ThrowIfCancellationRequested();
            // Deliberately reauthorize even a cache hit. A cached DTO is not a permission grant.
            if (!await authorizer.IsAllowed(permission, resourceId, ct))
                throw new UnauthorizedAccessException("Widget data read denied.");
            var key = new Key(query, typeof(TArguments), arguments, typeof(TResult), permission, resourceId);
            if (results.TryGetValue(key, out var value))
            {
                activity?.SetTag("data.cache_hit", true);
                Interlocked.Increment(ref hits);
                return (TResult)value;
            }
            activity?.SetTag("data.cache_hit", false);
            Interlocked.Increment(ref misses);
            var result = await load(ct) ?? throw new InvalidOperationException("Data reads must return a DTO.");
            ct.ThrowIfCancellationRequested();
            if (results.Count < 128) results.Add(key, result);
            else Interlocked.Exchange(ref capacityExceeded, 1); // Continue uncached; never fail the business read.
            return result;
        }
        catch (Exception exception) { UiDiagnostics.Failed(activity, exception); throw; }
        finally { if (acquired) { inside.Value = false; serial.Release(); } }
    }

    public DataReadSummary Snapshot() => new(Volatile.Read(ref hits), Volatile.Read(ref misses), Volatile.Read(ref capacityExceeded) != 0);
}
