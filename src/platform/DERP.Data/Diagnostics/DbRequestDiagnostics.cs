using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace DERP.Data;

public sealed record SqlRequestSummary(int CommandCount, double DurationMs, int PotentialDuplicates,
    int FailedCount, int CancelledCount, bool Truncated, int IncompleteCount);

/// <summary>Explicitly enabled, request-owned EF command observation. Never retains SQL or parameters.</summary>
public sealed class DbRequestDiagnostics : IDisposable
{
    public static readonly ActivitySource Source = new("DERP.Data");
    private static readonly AsyncLocal<DbRequestDiagnostics?> Ambient = new();
    private static readonly byte[] FingerprintKey = RandomNumberGenerator.GetBytes(32);
    private sealed record Execution(Activity? Activity, string? Fingerprint);
    private readonly object gate = new();
    private readonly Dictionary<Guid, Execution> active = [];
    private readonly HashSet<string> fingerprints = [];
    private readonly DbRequestDiagnostics? previous;
    private int count, duplicates, failed, cancelled;
    private double duration;
    private bool truncated, disposed;

    private DbRequestDiagnostics()
    {
        previous = Ambient.Value;
        Ambient.Value = this;
    }

    public static DbRequestDiagnostics Begin() => new();
    internal static DbRequestDiagnostics? Current => Ambient.Value;

    internal void Start(Guid id, string sql, string kind)
    {
        lock (gate)
        {
            if (disposed) return;
            count++;
            string? fingerprint = null;
            if (sql.Length <= 65536 && fingerprints.Count < 256)
            {
                var bytes = Encoding.UTF8.GetBytes(sql);
                try { fingerprint = Convert.ToHexString(HMACSHA256.HashData(FingerprintKey, bytes)); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
                if (!fingerprints.Add(fingerprint)) duplicates++;
            }
            else truncated = true;
            if (active.Count >= 256) { truncated = true; return; }
            var activity = Source.StartActivity("db.command", ActivityKind.Client)
                ?.SetTag("db.command.kind", kind)?.SetTag("db.query.fingerprint", fingerprint);
            active[id] = new(activity, fingerprint);
        }
    }

    internal void End(Guid id, TimeSpan elapsed, string? error = null)
    {
        Execution? execution;
        lock (gate)
        {
            if (disposed || !active.Remove(id, out execution)) return;
            duration += Math.Max(0, elapsed.TotalMilliseconds);
            if (error == "failed") failed++;
            if (error == "cancelled") cancelled++;
        }
        execution.Activity?.SetTag("db.duration_ms", Math.Max(0, elapsed.TotalMilliseconds));
        if (error is not null) execution.Activity?.SetStatus(ActivityStatusCode.Error).SetTag("error.code", error);
        execution.Activity?.Dispose();
    }

    public SqlRequestSummary Snapshot()
    {
        lock (gate) return new(count, duration, duplicates, failed, cancelled, truncated, active.Count);
    }

    public void Dispose()
    {
        Execution[] unfinished;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            unfinished = active.Values.ToArray();
            active.Clear();
            fingerprints.Clear();
        }
        Ambient.Value = previous;
        foreach (var execution in unfinished)
        {
            execution.Activity?.SetStatus(ActivityStatusCode.Error).SetTag("error.code", "abandoned");
            execution.Activity?.Dispose();
        }
    }
}
