using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.RuntimeManagement;

public sealed record RuntimePage(IReadOnlyList<RuntimeInstanceSummary> Rows, int Limit, int Offset);
public sealed record RuntimeRoleHeartbeat(DateTimeOffset LastHeartbeatAt, bool Available);
public sealed record RuntimeInstanceSummary(string InstanceId, string HostName, string ApplicationVersion,
    IReadOnlyList<string> ActiveRoles, DateTimeOffset StartedAt, DateTimeOffset LastHeartbeatAt, bool Available);
public sealed record RuntimeHeartbeatOptions
{
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan UnavailableAfter { get; init; } = TimeSpan.FromSeconds(60);
}
public sealed class RuntimeQueries(RuntimeDbContext db, IOperationAuthorizer authorizer, RuntimeHeartbeatOptions options)
{
    public async Task<IReadOnlyList<RuntimeRoleDescription>> Roles(CancellationToken ct = default)
    { await Require(ct); return RuntimeRoles.All; }
    public async Task<RuntimePage> List(int limit = 50, int offset = 0, CancellationToken ct = default)
    {
        await Require(ct);
        if (limit is < 1 or > 100 || offset is < 0 or > 100000) throw new ArgumentException("Limit 1–100; offset 0–100000.");
        var now = await Clock(ct);
        var rows = await db.Instances.AsNoTracking().OrderByDescending(i => i.LastHeartbeatAt).ThenBy(i => i.InstanceId)
            .Skip(offset).Take(limit).ToListAsync(ct);
        return new(rows.Select(r => Snapshot(r, now)).ToArray(), limit, offset);
    }
    public async Task<RuntimeInstanceSummary> Describe(string id, CancellationToken ct = default)
    {
        await Require(ct);
        if (string.IsNullOrWhiteSpace(id) || id.Length > 200) throw new ArgumentException("Invalid instance ID.");
        var row = await db.Instances.AsNoTracking().SingleOrDefaultAsync(i => i.InstanceId == id, ct) ?? throw new KeyNotFoundException("Instance was not found.");
        return Snapshot(row, await Clock(ct));
    }
    public async Task<RuntimeRoleHeartbeat?> LatestRoleHeartbeat(string role, string? exceptInstance = null, CancellationToken ct = default)
    {
        await Require(ct);
        if (!RuntimeRoles.All.Any(known => known.Key == role)) throw new ArgumentException("Unknown runtime role.");
        var now = await Clock(ct);
        var last = await db.Instances.AsNoTracking()
            .Where(i => i.ActiveRoles.Contains(role) && (exceptInstance == null || i.InstanceId != exceptInstance))
            .OrderByDescending(i => i.LastHeartbeatAt).Select(i => (DateTimeOffset?)i.LastHeartbeatAt).FirstOrDefaultAsync(ct);
        return last is { } at ? new(at, at >= now - options.UnavailableAfter) : null;
    }

    private Task<DateTimeOffset> Clock(CancellationToken ct) =>
        db.Database.SqlQuery<DateTimeOffset>($"SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
    private RuntimeInstanceSummary Snapshot(RuntimeInstance row, DateTimeOffset now) => new(row.InstanceId,row.HostName,row.ApplicationVersion,
        Array.AsReadOnly(row.ActiveRoles),row.StartedAt,row.LastHeartbeatAt,row.LastHeartbeatAt >= now - options.UnavailableAfter);
    private async Task Require(CancellationToken ct)
    { if (!await authorizer.IsAllowed("runtime.instances.read", Guid.Empty, ct)) throw new UnauthorizedAccessException(); }
}

/// <summary>Infrastructure-only heartbeat writer. Availability does not establish job ownership.</summary>
public sealed class RuntimeHeartbeat(NpgsqlDataSource source)
{
    public async Task Record(string id, string host, string version, IReadOnlySet<string> roles, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 200 || string.IsNullOrWhiteSpace(host) || host.Length > 200 ||
            string.IsNullOrWhiteSpace(version) || version.Length > 200 || roles.Count == 0 ||
            roles.Any(r => !RuntimeRoles.All.Any(known => known.Key == r))) throw new ArgumentException("Invalid runtime identity.");
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO runtime.instances(instance_id,host_name,application_version,active_roles,started_at,last_heartbeat_at)
            VALUES (@id,@host,@version,@roles,clock_timestamp(),clock_timestamp())
            ON CONFLICT (instance_id) DO UPDATE SET last_heartbeat_at=clock_timestamp()
            WHERE instances.host_name=EXCLUDED.host_name AND instances.application_version=EXCLUDED.application_version
              AND instances.active_roles=EXCLUDED.active_roles
            """, connection);
        command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("host",host);
        command.Parameters.AddWithValue("version",version); command.Parameters.AddWithValue("roles",roles.Order(StringComparer.Ordinal).ToArray());
        if (await command.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Instance identity was reused with different metadata.");
    }
}
