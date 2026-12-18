using System.Globalization;
using Npgsql;

namespace DERP.DatabaseAdministration;

internal sealed partial class PostgresDiagnostics
{
    private const int RelationBudget = 4096;
    private const string PhysicalRelations = """
        c.relkind IN ('r', 'm') AND n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
        """;
    private const string MeasuredRelations = """
        SELECT c.oid, n.nspname, c.relname, COALESCE(pg_table_size(c.oid), 0) AS table_bytes,
            COALESCE(pg_indexes_size(c.oid), 0) AS index_bytes,
            COALESCE(pg_total_relation_size(NULLIF(c.reltoastrelid, 0)), 0) AS toast_bytes,
            COALESCE(s.n_live_tup, 0) AS live_rows, COALESCE(s.n_dead_tup, 0) AS dead_rows,
            COALESCE(s.seq_scan, 0) AS seq_scans, COALESCE(s.idx_scan, 0) AS index_scans,
            greatest(s.last_vacuum, s.last_autovacuum) AS vacuum_at,
            greatest(s.last_analyze, s.last_autoanalyze) AS analyze_at, age(c.relfrozenxid) AS xid_age
        FROM candidates c JOIN pg_namespace n ON n.oid = c.relnamespace
        LEFT JOIN pg_stat_user_tables s ON s.relid = c.oid
        """;
    private const string TableProjection = """
        oid, nspname, relname, greatest(table_bytes - toast_bytes, 0), index_bytes, toast_bytes,
        table_bytes + index_bytes, live_rows, dead_rows, seq_scans, index_scans, vacuum_at, analyze_at, xid_age
        """;
    private static string? Owner(string schema) => schema == "quartz" ? "DERP.Scheduling" :
        Manifest.Value.FirstOrDefault(m => m.Schema == schema)?.Module;

    private static TableSummary TableRow(NpgsqlDataReader r)
    {
        var schema = r.GetString(1);
        return new(r.GetFieldValue<uint>(0).ToString(Invariant), schema, r.GetString(2), Owner(schema),
            Sizes(r, 3), r.GetInt64(7), r.GetInt64(8), r.GetInt64(9), r.GetInt64(10),
            MaybeDate(r, 11), MaybeDate(r, 12), r.GetInt32(13));
    }

    private static TableSizes Sizes(NpgsqlDataReader r, int start) =>
        new(r.GetInt64(start), r.GetInt64(start + 1), r.GetInt64(start + 2), r.GetInt64(start + 3));

    private static string CandidateSql(string condition) => $"""
        SELECT c.oid, c.relname, c.reltoastrelid, c.relnamespace, c.relfrozenxid
        FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE {PhysicalRelations} AND ({condition})
        """;

    private static string ManyCandidates => $"""
        WITH candidates AS MATERIALIZED (
            {CandidateSql("@schema IS NULL OR n.nspname = @schema")} ORDER BY c.oid LIMIT {RelationBudget}
        ), measured AS MATERIALIZED ({MeasuredRelations})
        """;

    private static object SchemaParameter(string? schema) => (object?)schema ?? DBNull.Value;

    private static void ValidateSchema(string? schema)
    {
        if (schema is not null && (schema.Length == 0 || System.Text.Encoding.UTF8.GetByteCount(schema) > 63 || schema.Contains('\0')))
            throw new ArgumentException("Invalid schema filter.");
    }

    private static async Task<DiagnosticPage<TableSummary>> ReadTables(Snapshot db, DatabaseSample sample, string? schema, int limit, int offset)
    {
        var rows = await db.Rows($"""
            {ManyCandidates}
            SELECT {TableProjection} FROM measured ORDER BY table_bytes + index_bytes DESC, nspname, relname, oid
            LIMIT @limit OFFSET @offset
            """, TableRow, ("schema", SchemaParameter(schema)), ("limit", limit + 1), ("offset", offset));
        var truncated = await db.One($"""
            SELECT EXISTS (SELECT 1 FROM ({CandidateSql("@schema IS NULL OR n.nspname = @schema")}) entries OFFSET {RelationBudget})
            """, r => r.GetBoolean(0), ("schema", SchemaParameter(schema)));
        return Page(sample, rows, limit, offset) with { ScanTruncated = truncated };
    }

    public Task<DiagnosticPage<TableSummary>> Tables(string? schema = null, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(DatabasePermissions.Catalog, async db =>
        {
            return await ReadTables(db, await db.Sample(), schema, limit, offset);
        }, ct, () => { ValidateSchema(schema); ValidatePage(limit, offset); });

    public Task<StorageSnapshot> Storage(string? schema = null, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Read(DatabasePermissions.Catalog, async db =>
        {
            var sample = await db.Sample();
            var tables = await ReadTables(db, sample, schema, limit, offset);
            var schemas = await db.Rows($"""
                {ManyCandidates}
                SELECT nspname, sum(greatest(table_bytes - toast_bytes, 0))::bigint, sum(index_bytes)::bigint,
                    sum(toast_bytes)::bigint, sum(table_bytes + index_bytes)::bigint
                FROM measured GROUP BY nspname ORDER BY sum(table_bytes + index_bytes) DESC, nspname
                """, r => new SchemaStorage(r.GetString(0), Owner(r.GetString(0)), Sizes(r, 1)), ("schema", SchemaParameter(schema)));
            var size = await db.One("SELECT pg_database_size(current_database())", r => r.GetInt64(0));
            return new StorageSnapshot(tables, size, schemas, tables.ScanTruncated);
        }, ct, () => { ValidateSchema(schema); ValidatePage(limit, offset); });

    private static uint ParseTable(string key) =>
        uint.TryParse(key, NumberStyles.None, Invariant, out var oid) && oid > 0 && oid.ToString(Invariant) == key
            ? oid : throw new ArgumentException("Invalid relation identity.");

    public Task<TableDetails> Table(string key, CancellationToken ct = default) => Read(DatabasePermissions.Catalog, async db =>
    {
        var oid = ParseTable(key);
        var sample = await db.Sample();
        var rows = await db.Rows($"""
            WITH candidates AS MATERIALIZED ({CandidateSql("c.oid = @oid")}), measured AS ({MeasuredRelations})
            SELECT {TableProjection} FROM measured
            """, TableRow, ("oid", oid));
        return new TableDetails(sample, rows.SingleOrDefault() ?? throw new KeyNotFoundException());
    }, ct, () => ParseTable(key));

    public Task<MigrationSnapshot> Migrations(CancellationToken ct = default) => Read(DatabasePermissions.Catalog, async db =>
    {
        var sample = await db.Sample();
        var results = new List<MigrationContextStatus>();
        var histories = await db.Rows("""
            SELECT n.nspname, has_schema_privilege(n.oid, 'USAGE') AND has_table_privilege(c.oid, 'SELECT')
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relname = '__EFMigrationsHistory' AND c.relkind = 'r' AND n.nspname = ANY(@schemas)
            """, r => (Schema: r.GetString(0), Readable: r.GetBoolean(1)), ("schemas", Manifest.Value.Select(m => m.Schema).ToArray()));
        var lookup = histories.ToDictionary(h => h.Schema, h => h.Readable, StringComparer.Ordinal);
        foreach (var context in Manifest.Value)
        {
            if (!lookup.TryGetValue(context.Schema, out var readable))
            {
                results.Add(new(context.Schema, context.Context, context.Module, "history absent", [], context.Expected, []));
                continue;
            }
            if (!readable)
            {
                results.Add(new(context.Schema, context.Context, context.Module, "insufficient privilege", [], [], []));
                continue;
            }
            var applied = await db.Rows($"""
                SELECT "MigrationId" FROM {Quote(context.Schema)}."__EFMigrationsHistory" ORDER BY "MigrationId" LIMIT 2049
                """, r => r.GetString(0));
            var pending = context.Expected.Except(applied, StringComparer.Ordinal).ToArray();
            var unknown = applied.Except(context.Expected, StringComparer.Ordinal).ToArray();
            var status = applied.Count > 2048 ? "history truncated" : unknown.Length > 0 ? "drift" :
                pending.Length > 0 ? "pending" : "up to date";
            results.Add(new(context.Schema, context.Context, context.Module, status, applied.Take(2048).ToArray(),
                applied.Count > 2048 ? [] : pending, unknown.Take(2048).ToArray()));
        }
        return new MigrationSnapshot(sample, results);
    }, ct);

    private static readonly IReadOnlyDictionary<string, string> Capabilities = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["pg_search"] = "Ranked full-text search", ["vector"] = "Vector search",
        ["pg_stat_statements"] = "Statement execution statistics", ["btree_gist"] = "GiST exclusion constraints",
        ["pg_trgm"] = "Trigram matching", ["postgis"] = "Geospatial types and operations"
    };

    public Task<ExtensionSnapshot> Extensions(CancellationToken ct = default) => Read(DatabasePermissions.Catalog, async db =>
    {
        var sample = await db.Sample();
        var extensions = await db.Rows("""
            SELECT e.extname, e.extversion, a.default_version
            FROM pg_extension e LEFT JOIN pg_available_extensions a ON a.name = e.extname
            UNION ALL
            SELECT a.name, NULL, a.default_version FROM pg_available_extensions a
            WHERE a.name = ANY(@expected) AND NOT EXISTS (SELECT FROM pg_extension e WHERE e.extname = a.name)
            ORDER BY 1
            """, r => new ExtensionStatus(r.GetString(0), MaybeString(r, 1), MaybeString(r, 2),
                r.IsDBNull(1) ? "available" : "installed", Capabilities.GetValueOrDefault(r.GetString(0))),
            ("expected", Capabilities.Keys.ToArray()));
        var statements = extensions.FindIndex(e => e.Name == "pg_stat_statements" && e.InstalledVersion is not null);
        if (statements >= 0 && await StatementSchema(db) is { } schema)
        {
            var operational = await db.Probe($"SELECT stats_reset FROM {Quote(schema)}.pg_stat_statements_info");
            if (operational && await StatementTrackingDisabled(db))
                extensions[statements] = extensions[statements] with { Status = "installed; statement tracking disabled" };
            else if (!operational) extensions[statements] = extensions[statements] with { Status = "installed; not operational or probe not permitted" };
        }
        extensions.AddRange(Capabilities.Where(e => extensions.All(x => x.Name != e.Key))
            .Select(e => new ExtensionStatus(e.Key, null, null, "not available", e.Value)).ToArray());
        return new ExtensionSnapshot(sample, extensions.OrderBy(e => e.Name, StringComparer.Ordinal).ToArray());
    }, ct);
}
