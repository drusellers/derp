using DERP.Abstractions;
using DERP.Data;
using DERP.DatabaseAdministration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Data.Tests;

public sealed class DatabaseDiagnosticsTests
{
    [Test]
    public void Connection_labels_are_bounded_and_keep_other_settings()
    {
        var role = PostgresApplicationName.ForRoles(["ui", "api"]);
        var settings = new NpgsqlConnectionStringBuilder(PostgresApplicationName.Apply("Host=localhost;Database=test;Port=1234;Application Name=old", role));
        Assert.That(settings.ApplicationName, Is.EqualTo("derp/api+ui"));
        Assert.That(settings.Port, Is.EqualTo(1234));
        Assert.That(PostgresApplicationName.Bucket("arbitrary-application-name"), Is.EqualTo("other / unknown"));
        Assert.That(PostgresApplicationName.Bucket(role), Is.EqualTo(role));
        var test = "Host=localhost;Database=test;Application Name=derp/tests";
        Assert.That(PostgresApplicationName.Apply(test, "derp/cli", preserveTestLabel: true), Is.EqualTo(test));
    }

    [Test]
    public async Task Authorization_precedes_configuration_and_validation()
    {
        await using var anonymous = Provider(null, false);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Queries(anonymous).Session("invalid"));
        await using var permitted = Provider(null, false, DatabasePermissions.Activity, DatabasePermissions.Health);
        Assert.ThrowsAsync<ArgumentException>(async () => await Queries(permitted).Session("invalid"));
        Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await Queries(permitted).Status())!.Code,
            Is.EqualTo("database_monitor_unconfigured"));
    }

    [Test]
    public async Task Unreachable_monitor_is_distinct_from_unconfigured()
    {
        if (OperatingSystem.IsWindows()) Assert.Ignore("Uses a deliberately nonexistent Unix socket.");
        var location = Path.Combine("/tmp", "derp_monitor_" + Guid.NewGuid().ToString("N"));
        var connection = new NpgsqlConnectionStringBuilder { Host = location, Database = "monitor", Username = "monitor" };
        await using var host = Provider(connection.ConnectionString, false, DatabasePermissions.Health);
        Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await Queries(host).Status())!.Code,
            Is.EqualTo("database_monitor_unreachable"));
    }

    [Test]
    public async Task Restricted_monitor_reads_real_catalog_sessions_locks_and_statement_statistics()
    {
        var configured = Environment.GetEnvironmentVariable("DERP_DATABASE_MONITOR_TEST_POSTGRES_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("DERP_TEST_POSTGRES_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured)) Assert.Ignore("Configure a disposable PostgreSQL test server with pg_stat_statements preloaded.");
        var suffix = Guid.NewGuid().ToString("N");
        var database = "derp_monitor_" + suffix;
        var login = "derp_reader_" + suffix;
        var password = Guid.NewGuid().ToString("N");
        var settings = new NpgsqlConnectionStringBuilder(configured) { Pooling = false, Database = "postgres", ApplicationName = "derp/tests" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await Execute(admin, $"CREATE DATABASE {database}");
        try
        {
            await Execute(admin, $"CREATE ROLE {login} LOGIN PASSWORD '{password}'; GRANT pg_read_all_stats TO {login}");
            settings.Database = database;
            await using var target = new NpgsqlConnection(settings.ConnectionString);
            await target.OpenAsync();
            await Execute(target, $"""
                CREATE TABLE public.monitor_fixture (id integer PRIMARY KEY, quantity int);
                INSERT INTO public.monitor_fixture VALUES (1, 22);
                CREATE SCHEMA system; CREATE SCHEMA "IAM";
                CREATE TABLE system."__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY);
                INSERT INTO system."__EFMigrationsHistory" VALUES ('unknown_fixture');
                CREATE TABLE "IAM"."__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY);
                GRANT USAGE ON SCHEMA system TO {login};
                GRANT SELECT ON system."__EFMigrationsHistory" TO {login};
                """);
            var monitor = new NpgsqlConnectionStringBuilder(settings.ConnectionString) { Username = login, Password = password };
            await using var provider = Provider(monitor.ConnectionString, true, DatabasePermissions.All.ToArray());
            var queries = Queries(provider);
            Assert.That((await queries.Status()).Sample.Database, Is.EqualTo(database));
            Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await queries.Statements())!.Code,
                Is.EqualTo("database_query_extension_missing"));
            await Execute(target, "CREATE EXTENSION pg_stat_statements");
            Assert.That((await queries.Extensions()).Extensions.Single(e => e.Name == "pg_stat_statements").Status, Is.EqualTo("installed"));
            var storage = await queries.Storage();
            var table = storage.Tables.Rows.Single(r => r.Name == "monitor_fixture");
            Assert.That((await queries.Table(table.Key)).Table.Size.TotalBytes, Is.GreaterThan(0));
            Assert.That((await queries.Tables("absent")).Rows, Is.Empty);
            Assert.ThrowsAsync<KeyNotFoundException>(async () => await queries.Table("4294967295"));
            await using (var historyLock = await target.BeginTransactionAsync())
            {
                await Execute(target, "LOCK TABLE system.\"__EFMigrationsHistory\" IN ACCESS EXCLUSIVE MODE", historyLock);
                Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await queries.Migrations())!.Code,
                    Is.EqualTo("database_monitor_timeout"));
                await historyLock.RollbackAsync();
            }
            var migrations = (await queries.Migrations()).Contexts;
            Assert.That(migrations.Single(m => m.Schema == "system").Unknown, Is.EqualTo(new[] { "unknown_fixture" }));
            Assert.That(migrations.Single(m => m.Schema == "IAM").Status, Is.EqualTo("insufficient privilege"));
            Assert.That(migrations.Single(m => m.Schema == "stock").Status, Is.EqualTo("history absent"));

            await using var runtime = NpgsqlDataSource.Create(settings.ConnectionString);
            var setup = provider.GetRequiredService<DatabaseSetupProbe>();
            var before = await setup.Check(runtime);
            Assert.That(before, Is.EqualTo(new DatabaseSetupSnapshot(true, true, new(true, false, true, true), true, database)));
            await Execute(target, $"GRANT USAGE ON SCHEMA \"IAM\" TO {login}; GRANT SELECT ON \"IAM\".\"__EFMigrationsHistory\" TO {login}");
            var after = await setup.Check(runtime);
            Assert.That(after, Is.EqualTo(new DatabaseSetupSnapshot(true, true, new(true, true, true, true), true, database)));

            await using var restricted = new NpgsqlConnection(monitor.ConnectionString);
            await restricted.OpenAsync();
            Assert.ThrowsAsync<PostgresException>(async () => await Execute(restricted, "UPDATE public.monitor_fixture SET quantity = 0"));

            await using var blockerTx = await target.BeginTransactionAsync();
            await Execute(target, "UPDATE public.monitor_fixture SET quantity = 42 WHERE id = 1", blockerTx);
            await using var waiting = new NpgsqlConnection(settings.ConnectionString);
            await waiting.OpenAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var update = new NpgsqlCommand("UPDATE public.monitor_fixture SET quantity = 100 WHERE id = 1", waiting);
            var blocked = update.ExecuteNonQueryAsync(timeout.Token);
            try
            {
                BlockingSession? hit = null;
                for (var attempt = 0; attempt < 40 && hit is null; attempt++)
                {
                    hit = (await queries.Locks()).Waiting.Rows.FirstOrDefault(s => s.Session.Pid == waiting.ProcessID);
                    if (hit is null) await Task.Delay(50, timeout.Token);
                }
                Assert.That(hit, Is.Not.Null);
                Assert.That(hit!.Blockers.Single().Pid, Is.EqualTo(target.ProcessID));
                Assert.That((await queries.Session(hit.Session.Key)).Blockers.Single().Pid, Is.EqualTo(target.ProcessID));
                var activity = await queries.Activity();
                Assert.That(activity.Hosts.Any(h => h.HostRole == "derp/tests"), Is.True);
                Assert.That(activity.Sessions.Rows.Any(s => s.Pid == admin.ProcessID), Is.False);
            }
            finally
            {
                await blockerTx.RollbackAsync();
                await blocked;
            }

            await Execute(admin, "SELECT 71 AS dba_cross_database_fixture");
            await using var foreignEntry = new NpgsqlCommand("""
                SELECT userid::text || '_' || queryid::text || '_' || toplevel::int::text
                FROM public.pg_stat_statements(true) WHERE dbid <> (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND query LIKE 'SELECT % AS dba_cross_database_fixture' LIMIT 1
                """, target);
            var foreignKey = (string)(await foreignEntry.ExecuteScalarAsync())!;
            Assert.That(foreignKey, Is.Not.Empty);
            Assert.ThrowsAsync<KeyNotFoundException>(async () => await queries.Statement(foreignKey));
            await Execute(target, "SELECT sum(quantity) FROM public.monitor_fixture");
            var sortNames = new[] { "total-time", "mean-time", "max-time", "calls", "rows", "shared-reads", "temp-writes", "wal-bytes" };
            foreach (var sort in sortNames) Assert.That((await queries.Statements(sort, 2)).Statements.Rows.Count, Is.InRange(1, 2));
            var entries = (await queries.Statements("total-time", 100)).Statements.Rows;
            StatementDetails? found = null;
            foreach (var entry in entries)
            {
                var detail = await queries.Statement(entry.Key, includeText: true);
                if (detail.StatementText?.StartsWith("SELECT sum(quantity) FROM public.monitor_fixture", StringComparison.Ordinal) == true)
                { found = detail; break; }
            }
            Assert.That(found, Is.Not.Null);
            Assert.That((await queries.Statement(found!.Statement.Key)).StatementText, Is.Null);
            await using var noTextGrant = Provider(monitor.ConnectionString, true, DatabasePermissions.Queries);
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Queries(noTextGrant).Statement(found.Statement.Key, true));
            await using var disabled = Provider(monitor.ConnectionString, false, DatabasePermissions.Queries, DatabasePermissions.QueryText);
            Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Queries(disabled).Statement(found.Statement.Key, true));
            Assert.ThrowsAsync<KeyNotFoundException>(async () => await queries.Statement("4294967295_-9223372036854775808_1"));

            await Execute(admin, $"REVOKE pg_read_all_stats FROM {login}");
            Assert.That((await queries.Status()).ActivityUnavailable, Is.EqualTo("database_monitor_insufficient_privilege"));
            Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await queries.Activity())!.Code,
                Is.EqualTo("database_monitor_insufficient_privilege"));
        }
        finally
        {
            await Execute(admin, $"DROP DATABASE {database} WITH (FORCE)");
            await Execute(admin, $"DROP ROLE IF EXISTS {login}");
        }
    }

    [Test]
    public async Task Installed_extension_without_preload_is_not_reported_as_ready()
    {
        var configured = Environment.GetEnvironmentVariable("DERP_DATABASE_MONITOR_NO_PRELOAD_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured)) Assert.Ignore("Configure a disposable PostgreSQL test server without pg_stat_statements preloaded.");
        var database = "derp_monitor_nopreload_" + Guid.NewGuid().ToString("N");
        var settings = new NpgsqlConnectionStringBuilder(configured) { Pooling = false, Database = "postgres", ApplicationName = "derp/tests" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await Execute(admin, $"CREATE DATABASE {database}");
        try
        {
            settings.Database = database;
            await using var target = new NpgsqlConnection(settings.ConnectionString);
            await target.OpenAsync();
            await Execute(target, "CREATE EXTENSION pg_stat_statements");
            await using var services = Provider(settings.ConnectionString, false, DatabasePermissions.Queries, DatabasePermissions.Catalog);
            var queries = Queries(services);
            Assert.That((await queries.Extensions()).Extensions.Single(e => e.Name == "pg_stat_statements").Status, Does.Contain("not operational"));
            Assert.That(Assert.ThrowsAsync<DatabaseUnavailableException>(async () => await queries.Statements())!.Code,
                Is.EqualTo("database_query_extension_unavailable"));
        }
        finally { await Execute(admin, $"DROP DATABASE {database} WITH (FORCE)"); }
    }

    private static ServiceProvider Provider(string? connection, bool text, params string[] permissions) => new ServiceCollection()
        .AddSingleton(new DatabaseMonitoringOptions(connection, text))
        .AddSingleton<IOperationAuthorizer>(new Grants(permissions))
        .AddDatabaseAdministration().BuildServiceProvider();

    private static IDatabaseDiagnostics Queries(ServiceProvider services) => services.GetRequiredService<IDatabaseDiagnostics>();

    private static async Task Execute(NpgsqlConnection connection, string sql, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class Grants(string[] permissions) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(permissions.Contains(operation, StringComparer.Ordinal));
    }
}
