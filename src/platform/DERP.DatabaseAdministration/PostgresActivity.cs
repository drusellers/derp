using System.Globalization;
using DERP.Data;
using Npgsql;

namespace DERP.DatabaseAdministration;

internal sealed partial class PostgresDiagnostics
{
    private const string SessionProjection = """
        pid, backend_start, application_name, usename, state, xact_start, wait_event_type, wait_event
        """;
    private const string CurrentClient = "datname = current_database() AND backend_type = 'client backend' AND pid <> pg_backend_pid()";
    private static string SessionKey(int pid, DateTimeOffset start) => FormattableString.Invariant($"{pid}-{start.UtcTicks}");

    private static (int Pid, DateTimeOffset Start) ParseSession(string key)
    {
        var sep = key.IndexOf('-');
        if (sep > 0 && key.Length <= 31 &&
            int.TryParse(key.AsSpan(0, sep), NumberStyles.None, Invariant, out var pid) && pid > 0 &&
            long.TryParse(key.AsSpan(sep + 1), NumberStyles.None, Invariant, out var ticks) &&
            ticks > 0 && ticks < DateTimeOffset.MaxValue.Ticks)
        {
            var start = new DateTimeOffset(ticks, TimeSpan.Zero);
            if (key == SessionKey(pid, start)) return (pid, start);
        }
        throw new ArgumentException("Invalid session identity.");
    }

    private static SessionSummary SessionRow(NpgsqlDataReader r)
    {
        var pid = r.GetInt32(0);
        var start = Date(r, 1);
        return new(SessionKey(pid, start), pid, start, PostgresApplicationName.Bucket(MaybeString(r, 2)),
            MaybeString(r, 3), MaybeString(r, 4), MaybeDate(r, 5), MaybeString(r, 6), MaybeString(r, 7));
    }

    private static Task<ActivityHealth> GetActivityHealth(Snapshot db) => db.One($"""
        SELECT count(*) FILTER (WHERE state = 'active')::int, count(*) FILTER (WHERE state = 'idle')::int,
          count(*) FILTER (WHERE state LIKE 'idle in transaction%')::int,
          count(*) FILTER (WHERE state IS NULL OR (state NOT IN ('active', 'idle') AND state NOT LIKE 'idle in transaction%'))::int,
          count(*) FILTER (WHERE wait_event_type = 'Lock')::int
        FROM pg_stat_activity WHERE {CurrentClient}
        """, r => new ActivityHealth(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4)));

    public Task<ActivitySnapshot> Activity(int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(DatabasePermissions.Activity, async db =>
        {
            await db.RequireStatistics();
            var sample = await db.Sample();
            var totals = await GetActivityHealth(db);
            var hosts = await db.Rows($"""
                SELECT application_name, count(*)::int FROM pg_stat_activity WHERE {CurrentClient} GROUP BY application_name
                """, r => new HostConnections(PostgresApplicationName.Bucket(MaybeString(r, 0)), r.GetInt32(1)));
            var rows = await db.Rows($"""
                SELECT {SessionProjection} FROM pg_stat_activity WHERE {CurrentClient}
                ORDER BY state = 'active' DESC NULLS LAST, xact_start NULLS LAST, pid LIMIT @limit OFFSET @offset
                """, SessionRow, ("limit", limit + 1), ("offset", offset));
            return new ActivitySnapshot(Page(sample, rows, limit, offset), totals,
                hosts.GroupBy(r => r.HostRole, StringComparer.Ordinal).Select(g => new HostConnections(g.Key, g.Sum(r => r.Count)))
                    .OrderByDescending(r => r.Count).ThenBy(r => r.HostRole, StringComparer.Ordinal).ToArray());
        }, ct, () => ValidatePage(limit, offset));

    public Task<SessionDetails> Session(string key, CancellationToken ct = default) => Read(DatabasePermissions.Activity, async db =>
    {
        var (pid, started) = ParseSession(key);
        await db.RequireStatistics();
        var sample = await db.Sample();
        var session = (await db.Rows($"""
            SELECT {SessionProjection} FROM pg_stat_activity WHERE {CurrentClient} AND pid = @pid AND backend_start = @start
            """, SessionRow, ("pid", pid), ("start", started))).SingleOrDefault() ?? throw new KeyNotFoundException();
        var blockers = session.WaitType == "Lock" ? await GetBlockers(db, [session]) : [];
        return new SessionDetails(sample, session, blockers.GetValueOrDefault(pid) ?? []);
    }, ct, () => ParseSession(key));

    private static async Task<Dictionary<int, Blocker[]>> GetBlockers(Snapshot db, IReadOnlyList<SessionSummary> sessions)
    {
        if (sessions.Count == 0) return [];
        var edges = await db.Rows("""
            SELECT w.pid, edge.blocker, a.pid, a.backend_start
            FROM unnest(@pids::int[], @starts::timestamptz[]) AS w(pid, started)
            JOIN pg_stat_activity waiting ON waiting.pid = w.pid AND waiting.backend_start = w.started
            CROSS JOIN LATERAL (
              SELECT DISTINCT p AS blocker FROM unnest(pg_blocking_pids(w.pid)) p ORDER BY p LIMIT 32
            ) edge
            LEFT JOIN pg_stat_activity a ON a.pid = edge.blocker AND a.datname = current_database()
            ORDER BY w.pid, edge.blocker
            """, r => (Waiting: r.GetInt32(0), Blocker: r.GetInt32(1) == 0 ? new Blocker("prepared", null, null) :
                r.IsDBNull(2) || r.IsDBNull(3) ? new Blocker("external or gone", null, null) :
                new Blocker("session", SessionKey(r.GetInt32(2), Date(r, 3)), r.GetInt32(2))),
            ("pids", sessions.Select(s => s.Pid).ToArray()), ("starts", sessions.Select(s => s.StartedAt.UtcDateTime).ToArray()));
        return edges.GroupBy(e => e.Waiting).ToDictionary(g => g.Key, g => g.Select(e => e.Blocker).Distinct().ToArray());
    }

    public Task<LockSnapshot> Locks(int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(DatabasePermissions.Activity, async db =>
        {
            await db.RequireStatistics();
            var sample = await db.Sample();
            var sessions = await db.Rows($"""
                SELECT {SessionProjection} FROM pg_stat_activity WHERE {CurrentClient} AND wait_event_type = 'Lock'
                ORDER BY xact_start NULLS LAST, pid LIMIT @limit OFFSET @offset
                """, SessionRow, ("limit", limit + 1), ("offset", offset));
            var visible = sessions.Take(limit).ToArray();
            var blockers = await GetBlockers(db, visible);
            var starts = visible.Length == 0 ? [] : await db.Rows("""
                SELECT l.pid, min(l.waitstart)
                FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid
                JOIN unnest(@pids::int[], @starts::timestamptz[]) waiting(pid, started)
                  ON waiting.pid = a.pid AND waiting.started = a.backend_start
                WHERE NOT l.granted GROUP BY l.pid
                """, r => (Pid: r.GetInt32(0), Started: MaybeDate(r, 1)),
                ("pids", visible.Select(s => s.Pid).ToArray()), ("starts", visible.Select(s => s.StartedAt.UtcDateTime).ToArray()));
            var waitingSince = starts.ToDictionary(x => x.Pid, x => x.Started);
            var summary = await db.Rows("""
                SELECT locktype, count(*) FILTER (WHERE granted), count(*) FILTER (WHERE NOT granted)
                FROM pg_locks l WHERE l.database = (SELECT oid FROM pg_database WHERE datname = current_database())
                   OR l.pid IN (SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid())
                GROUP BY locktype ORDER BY locktype
                """, r => new LockTypeCount(r.GetString(0), r.GetInt64(1), r.GetInt64(2)));
            var (deadlocks, reset) = await db.One("SELECT deadlocks, stats_reset FROM pg_stat_database WHERE datname = current_database()",
                r => (r.GetInt64(0), MaybeDate(r, 1)));
            return new LockSnapshot(Page(sample, sessions.Select(s => new BlockingSession(s, blockers.GetValueOrDefault(s.Pid) ?? [], waitingSince.GetValueOrDefault(s.Pid))).ToList(),
                limit, offset), summary, deadlocks, reset);
        }, ct, () => ValidatePage(limit, offset));
}
