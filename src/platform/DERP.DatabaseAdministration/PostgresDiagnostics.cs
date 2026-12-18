using System.Globalization;
using System.Text.Json;
using DERP.Abstractions;
using Npgsql;

namespace DERP.DatabaseAdministration;

internal sealed partial class PostgresDiagnostics(MonitoringDataSource source, IOperationAuthorizer authorizer,
    DatabaseMonitoringOptions options) : IDatabaseDiagnostics
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Lazy<ManifestContext[]> Manifest = new(() =>
    {
        using var stream = typeof(PostgresDiagnostics).Assembly.GetManifestResourceStream("DERP.DatabaseAdministration.migration-manifest.json")
            ?? throw new InvalidOperationException("Missing database migration manifest.");
        return JsonSerializer.Deserialize<ManifestContext[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    });

    private sealed record ManifestContext(string Schema, string Context, string? Module, string[] Expected);

    private async Task<T> Read<T>(string permission, Func<Snapshot, Task<T>> read, CancellationToken ct,
        Action? validate = null, bool includeStatementText = false)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException();
        if (includeStatementText && (!options.EnableQueryText ||
            !await authorizer.IsAllowed(DatabasePermissions.QueryText, Guid.Empty, ct))) throw new UnauthorizedAccessException();
        validate?.Invoke();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            await using var connection = await source.Open(budget.Token);
            await using var transaction = await connection.BeginTransactionAsync(budget.Token);
            await using (var prepare = new NpgsqlCommand("""
                SET TRANSACTION READ ONLY;
                SET LOCAL search_path = pg_catalog;
                SET LOCAL statement_timeout = '3500ms';
                SET LOCAL lock_timeout = '1000ms';
                """, connection, transaction))
                await prepare.ExecuteNonQueryAsync(budget.Token);
            var snapshot = new Snapshot(connection, transaction, budget.Token);
            var result = await read(snapshot);
            await transaction.CommitAsync(budget.Token);
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && budget.IsCancellationRequested)
        { throw new DatabaseUnavailableException("database_monitor_timeout"); }
        catch (PostgresException ex) when (ex.SqlState is "57014" or "55P03")
        { throw new DatabaseUnavailableException("database_monitor_timeout"); }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new DatabaseUnavailableException("database_monitor_insufficient_privilege"); }
        catch (NpgsqlException ex) when (ex.InnerException is TimeoutException)
        { throw new DatabaseUnavailableException("database_monitor_timeout"); }
        catch (NpgsqlException ex) when (ex is not PostgresException || ex.SqlState is "28P01" or "28000" or "3D000" or "57P03")
        { throw new DatabaseUnavailableException("database_monitor_unreachable"); }
        catch (NpgsqlException) { throw new DatabaseReadException(); }
    }

    private sealed class Snapshot(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        public async Task<List<T>> Rows<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object Value)[] args)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            foreach (var (name, value) in args)
                if (value is DBNull) command.Parameters.AddWithValue(name, NpgsqlTypes.NpgsqlDbType.Text, value);
                else if (value is uint) command.Parameters.AddWithValue(name, NpgsqlTypes.NpgsqlDbType.Oid, value);
                else command.Parameters.AddWithValue(name, value);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<T>();
            while (await reader.ReadAsync(ct)) rows.Add(map(reader));
            return rows;
        }

        public async Task<T> One<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object Value)[] args) =>
            (await Rows(sql, map, args)).Single();

        public async Task<bool> Probe(string sql)
        {
            await transaction.SaveAsync("extension_probe", ct);
            var operational = true;
            try
            {
                await using var command = new NpgsqlCommand(sql, connection, transaction);
                await command.ExecuteScalarAsync(ct);
            }
            catch (PostgresException ex) when (ex.SqlState is "55000" or "58P01" or "42P01" or "42883" or "42501")
            {
                await transaction.RollbackAsync("extension_probe", ct);
                operational = false;
            }
            await transaction.ReleaseAsync("extension_probe", ct);
            return operational;
        }

        public Task<DatabaseSample> Sample() => One("SELECT current_database(), clock_timestamp()", r => new DatabaseSample(r.GetString(0), Date(r, 1)));

        public Task<bool> CanReadStatistics() => One("SELECT pg_has_role('pg_read_all_stats', 'USAGE')", r => r.GetBoolean(0));

        public async Task RequireStatistics()
        {
            if (!await CanReadStatistics()) throw new DatabaseUnavailableException("database_monitor_insufficient_privilege");
        }
    }

    private static DateTimeOffset Date(NpgsqlDataReader r, int i) => r.GetFieldValue<DateTimeOffset>(i);
    private static DateTimeOffset? MaybeDate(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : Date(r, i);
    private static string? MaybeString(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static string Quote(string identifier)
    {
        using var builder = new NpgsqlCommandBuilder();
        return builder.QuoteIdentifier(identifier);
    }

    private static void ValidatePage(int limit, int offset)
    {
        if (limit is < 1 or > 100 || offset is < 0 or > 10_000)
            throw new ArgumentException("Limit must be 1–100 and offset 0–10000.");
    }

    private static DiagnosticPage<T> Page<T>(DatabaseSample sample, List<T> rows, int limit, int offset) =>
        new(sample, rows.Take(limit).ToArray(), limit, offset, rows.Count > limit);

    public Task<DatabaseStatus> Status(CancellationToken ct = default) => Read(DatabasePermissions.Health, async db =>
    {
        var sample = await db.Sample();
        var canReadStats = await db.CanReadStatistics();
        var server = await db.One("""
            SELECT current_setting('server_version'), pg_postmaster_start_time(),
              CASE WHEN @can_read_stats THEN (SELECT count(*)::int FROM pg_stat_activity WHERE backend_type = 'client backend') END,
              current_setting('max_connections')::int, pg_database_size(current_database()), xact_commit, xact_rollback,
              stats_reset, blks_hit::float8 / NULLIF(blks_hit::numeric + blks_read, 0)
            FROM pg_stat_database WHERE datname = current_database()
            """, r => new ServerHealth(r.GetString(0), Date(r, 1), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetInt32(3), r.GetInt64(4),
                r.GetInt64(5), r.GetInt64(6), MaybeDate(r, 7), r.IsDBNull(8) ? null : r.GetDouble(8)), ("can_read_stats", canReadStats));
        if (!canReadStats) return new DatabaseStatus(sample, server, null, "database_monitor_insufficient_privilege");
        var activity = await GetActivityHealth(db);
        return new DatabaseStatus(sample, server, activity, null);
    }, ct);
}
