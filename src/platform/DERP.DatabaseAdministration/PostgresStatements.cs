using System.Globalization;
using Npgsql;

namespace DERP.DatabaseAdministration;

internal sealed partial class PostgresDiagnostics
{
    private static readonly IReadOnlyDictionary<string, string> StatementSorts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["total-time"] = "total_exec_time", ["mean-time"] = "mean_exec_time", ["max-time"] = "max_exec_time",
        ["calls"] = "calls", ["rows"] = "rows", ["shared-reads"] = "shared_blks_read",
        ["temp-writes"] = "temp_blks_written", ["wal-bytes"] = "wal_bytes"
    };
    private const string StatementProjection = """
        userid, queryid, toplevel, calls, rows, total_exec_time, mean_exec_time, max_exec_time,
        shared_blks_read, temp_blks_written, wal_bytes
        """;
    private const string StatementScope = "dbid = (SELECT oid FROM pg_database WHERE datname = current_database()) AND queryid IS NOT NULL";

    private static string StatementKey(uint user, long query, bool top) => FormattableString.Invariant($"{user}_{query}_{(top ? 1 : 0)}");

    private static (uint User, long Query, bool Top) ParseStatement(string key)
    {
        if (key.Length <= 34 && key.Split('_') is [var u, var q, "0" or "1"] &&
            uint.TryParse(u, NumberStyles.None, Invariant, out var user) && user > 0 &&
            long.TryParse(q, NumberStyles.AllowLeadingSign, Invariant, out var query) &&
            StatementKey(user, query, key[^1] == '1') == key)
            return (user, query, key[^1] == '1');
        throw new ArgumentException("Invalid statement identity.");
    }

    private static StatementSummary StatementRow(NpgsqlDataReader r)
    {
        var user = r.GetFieldValue<uint>(0);
        var query = r.GetInt64(1);
        var top = r.GetBoolean(2);
        return new(StatementKey(user, query, top), query.ToString(Invariant), user, top, r.GetInt64(3), r.GetInt64(4),
            r.GetDouble(5), r.GetDouble(6), r.GetDouble(7), r.GetInt64(8), r.GetInt64(9), r.GetDecimal(10));
    }

    private static Task<string?> StatementSchema(Snapshot db) => db.One("""
        SELECT (SELECT n.nspname FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
          WHERE e.extname = 'pg_stat_statements')
        """, r => MaybeString(r, 0));

    private static Task<bool> StatementTrackingDisabled(Snapshot db) =>
        db.One("SELECT COALESCE(current_setting('pg_stat_statements.track', true) = 'none', false)", r => r.GetBoolean(0));

    private static async Task<(string Schema, DateTimeOffset? Reset)> RequireStatements(Snapshot db)
    {
        await db.RequireStatistics();
        var schema = await StatementSchema(db) ?? throw new DatabaseUnavailableException("database_query_extension_missing");
        var qualified = Quote(schema);
        if (await StatementTrackingDisabled(db))
            throw new DatabaseUnavailableException("database_query_extension_unavailable");
        try
        {
            var reset = await db.One($"SELECT stats_reset FROM {qualified}.pg_stat_statements_info", r => MaybeDate(r, 0));
            return (qualified, reset);
        }
        catch (PostgresException ex) when (ex.SqlState is "55000" or "58P01" or "42P01" or "42883")
        { throw new DatabaseUnavailableException("database_query_extension_unavailable"); }
    }

    public Task<StatementSnapshot> Statements(string sort = "total-time", int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(DatabasePermissions.Queries, async db =>
        {
            var order = StatementSorts[sort];
            var sample = await db.Sample();
            var (schema, reset) = await RequireStatements(db);
            var rows = await db.Rows($"""
                SELECT {StatementProjection} FROM {schema}.pg_stat_statements(false) WHERE {StatementScope}
                ORDER BY {order} DESC NULLS LAST, userid, queryid, toplevel LIMIT @limit OFFSET @offset
                """, StatementRow, ("limit", limit + 1), ("offset", offset));
            return new StatementSnapshot(Page(sample, rows, limit, offset), reset);
        }, ct, () =>
        {
            ValidatePage(limit, offset);
            if (!StatementSorts.ContainsKey(sort)) throw new ArgumentException("Unknown query ranking.");
        });

    public Task<StatementDetails> Statement(string key, bool includeText = false, CancellationToken ct = default) =>
        Read(DatabasePermissions.Queries, async db =>
        {
            var (user, query, top) = ParseStatement(key);
            var sample = await db.Sample();
            var (schema, reset) = await RequireStatements(db);
            var rows = await db.Rows($"""
                SELECT {StatementProjection}, {(includeText ? "left(query, 8192)" : "NULL::text")}
                FROM {schema}.pg_stat_statements({(includeText ? "true" : "false")})
                WHERE {StatementScope} AND userid = @user AND queryid = @query AND toplevel = @top
                """, r => new StatementDetails(sample, StatementRow(r), reset, MaybeString(r, 11)),
                ("user", user), ("query", query), ("top", top));
            return rows.SingleOrDefault() ?? throw new KeyNotFoundException();
        }, ct, () => ParseStatement(key), includeText);
}
