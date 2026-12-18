using Npgsql;

namespace DERP.DatabaseAdministration;

public sealed record DatabaseSetupFacts(bool LoginReady, bool GrantsReady, bool StatementsInstalled, bool StatementsReady);
public sealed record DatabaseSetupSnapshot(bool MonitorConfigured, bool MonitorConnected, DatabaseSetupFacts? Facts, bool StatementsChecked, string? CheckedDatabase);

/// <summary>Setup-only capability checks. The caller must enforce local operator access.
/// This never reads statement text, business rows or credentials.</summary>
public sealed class DatabaseSetupProbe
{
    private readonly MonitoringDataSource monitor;
    private readonly DatabaseMonitoringOptions options;

    internal DatabaseSetupProbe(MonitoringDataSource monitor, DatabaseMonitoringOptions options)
    {
        this.monitor = monitor;
        this.options = options;
    }

    public async Task<DatabaseSetupSnapshot> Check(NpgsqlDataSource runtime, CancellationToken ct = default)
    {
        var configured = !string.IsNullOrWhiteSpace(options.ConnectionString);
        var connected = false;
        string? checkedDatabase = null;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            // Before a monitor is configured, check only the fixed local task's role and capability
            // metadata in the runtime database. Never substitute this connection for diagnostics.
            await using var connection = configured ? await monitor.Open(budget.Token) : await runtime.OpenConnectionAsync(budget.Token);
            connected = configured;
            checkedDatabase = connection.Database;
            await using var tx = await connection.BeginTransactionAsync(budget.Token);
            await using (var prepare = new NpgsqlCommand("SET TRANSACTION READ ONLY; SET LOCAL search_path = pg_catalog", connection, tx))
                await prepare.ExecuteNonQueryAsync(budget.Token);

            const string sql = """
                WITH operator_role AS (
                    SELECT oid, rolcanlogin AND NOT
                        (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls) AS suitable
                    FROM pg_roles WHERE rolname = CASE WHEN @configured THEN current_user ELSE 'derp_monitor' END
                ), history AS (
                    SELECT c.oid, n.oid AS schema_oid
                    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE c.relkind = 'r' AND c.relname = '__EFMigrationsHistory'
                      AND n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
                )
                SELECT COALESCE((SELECT suitable FROM operator_role), false),
                    COALESCE((SELECT pg_has_role(r.oid, 'pg_read_all_stats', 'USAGE')
                        AND has_database_privilege(r.oid, current_database(), 'CONNECT')
                        AND (SELECT COALESCE(bool_and(has_schema_privilege(r.oid, schema_oid, 'USAGE')
                            AND has_table_privilege(r.oid, oid, 'SELECT')), false) FROM history)
                        FROM operator_role r), false),
                    (SELECT n.nspname FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
                        WHERE e.extname = 'pg_stat_statements'),
                    COALESCE(current_setting('pg_stat_statements.track', true) = 'none', false)
                """;
            bool login, grants, disabled;
            string? schema;
            await using (var command = new NpgsqlCommand(sql, connection, tx))
            {
                command.Parameters.AddWithValue("configured", configured);
                await using var row = await command.ExecuteReaderAsync(budget.Token);
                await row.ReadAsync(budget.Token);
                login = row.GetBoolean(0);
                grants = row.GetBoolean(1);
                schema = row.IsDBNull(2) ? null : row.GetString(2);
                disabled = row.GetBoolean(3);
            }

            var statements = false;
            var checkedStatements = true;
            if (schema is not null && !disabled)
            {
                try
                {
                    using var builder = new NpgsqlCommandBuilder();
                    await using var probe = new NpgsqlCommand($"SELECT 1 FROM {builder.QuoteIdentifier(schema)}.pg_stat_statements_info", connection, tx);
                    await probe.ExecuteScalarAsync(budget.Token);
                    statements = true;
                }
                catch (PostgresException error) when (error.SqlState is "55000" or "58P01" or "42P01" or "42883") { }
                catch (NpgsqlException) { checkedStatements = false; }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { checkedStatements = false; }
            }
            // Disposal rolls back the read-only transaction, including after a failed extension probe.
            return new(configured, connected, new(login, grants, schema is not null, statements), checkedStatements, checkedDatabase);
        }
        catch (Exception error) when (error is NpgsqlException or DatabaseUnavailableException or TimeoutException ||
            (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new(configured, connected, null, false, checkedDatabase);
        }
    }
}
