using DERP.Scheduling;
using DERP.RuntimeManagement;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Migrations.Tests;

public sealed class SchedulingMigrationTests
{
    [Test]
    public async Task Foundation_upgrades_existing_modules_without_rewriting_business_data()
    {
        await InDatabase(async connection =>
        {
            var contexts = ModuleContexts.CreateAll(connection);
            try
            {
                foreach (var context in contexts.Where(c => c is not SchedulingDbContext and not RuntimeDbContext))
                    await context.Database.MigrateAsync();
                var company = Guid.NewGuid();
                await contexts[0].Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO onboarding.local_company_binding(id,company_id) VALUES (1,{company});
                    """);
                for (var pass = 0; pass < 2; pass++)
                    foreach (var context in contexts.Where(c => c is SchedulingDbContext or RuntimeDbContext))
                        await context.Database.MigrateAsync();
                await using var db = new NpgsqlConnection(connection);
                await db.OpenAsync();
                await using var query = new NpgsqlCommand("SELECT company_id FROM onboarding.local_company_binding", db);
                Assert.That(await query.ExecuteScalarAsync(), Is.EqualTo(company));
                await using var schema = new NpgsqlCommand("""
                    SELECT count(*) FROM information_schema.columns
                    WHERE table_schema = 'quartz' AND table_name = 'qrtz_triggers'
                    AND column_name IN ('misfire_orig_fire_time','execution_group','preferred_node','preferred_node_auto')
                    """, db);
                Assert.That(await schema.ExecuteScalarAsync(), Is.EqualTo(4L), "Pinned Quartz 3.22.13 operational schema");
            }
            finally { foreach (var context in contexts) await context.DisposeAsync(); }
        });
    }

    [Test]
    public async Task Database_enforces_request_deduplication_concurrency_lifecycle_and_retained_evidence()
    {
        await InDatabase(async connection =>
        {
            await using var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>(SchedulingDbContext.Schema, connection));
            await using var runtime = new RuntimeDbContext(ModuleContexts.Options<RuntimeDbContext>(RuntimeDbContext.Schema, connection));
            await db.Database.MigrateAsync();
            await runtime.Database.MigrateAsync();
            var schedule = Guid.NewGuid();
            var revision = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                  (id,job_key,name,cron_expression,time_zone_id,is_enabled,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({schedule},'test.inspect','Inspect','0 0/15 * * * ?','UTC',false,jsonb_build_object(),'Skip',{revision},'admin','admin')
                """);
            var execution = Guid.NewGuid();
            var request = Guid.NewGuid();
            async Task Insert(Guid id, Guid requestId, string status = "Pending") =>
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO scheduling.job_executions
                      (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,
                       schedule_revision,request_id,request_fingerprint,started_at,runtime_instance_id,execution_token,quartz_fire_instance_id)
                    VALUES ({id},{schedule},'test.inspect','Manual','admin',clock_timestamp(),{status},jsonb_build_object(),'UTC',
                      {revision},{requestId},{new string('a', 64)},clock_timestamp(),'test-runtime',{Guid.NewGuid()},'fire-id')
                    """);
            await Insert(execution, request);
            var duplicate = Assert.ThrowsAsync<PostgresException>(() => Insert(Guid.NewGuid(), request));
            Assert.That(duplicate!.SqlState, Is.EqualTo("23505"));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE scheduling.job_executions SET status='Running' WHERE id={execution}
                """);
            var overlap = Assert.ThrowsAsync<PostgresException>(() => Insert(Guid.NewGuid(), Guid.NewGuid(), "Running"));
            Assert.That(overlap!.SqlState, Is.EqualTo("23505"));
            foreach (var sql in new[]
            {
                "UPDATE scheduling.job_executions SET parameters = jsonb_build_object('changed',true)",
                "UPDATE scheduling.job_executions SET status='Pending'",
                "DELETE FROM scheduling.job_executions",
                "TRUNCATE scheduling.job_executions"
            })
            {
                var error = Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
                Assert.That(error!.SqlState, Is.EqualTo("23514"), sql);
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE scheduling.job_executions SET status='Succeeded', completed_at=clock_timestamp() WHERE id={execution}
                """);
            var immutable = Assert.ThrowsAsync<PostgresException>(() =>
                db.Database.ExecuteSqlRawAsync("UPDATE scheduling.job_executions SET error_message='overwritten'"));
            Assert.That(immutable!.SqlState, Is.EqualTo("23514"));
            var invalidRoles = Assert.ThrowsAsync<PostgresException>(() => runtime.Database.ExecuteSqlRawAsync("""
                INSERT INTO runtime.instances(instance_id,host_name,application_version,active_roles,started_at,last_heartbeat_at)
                VALUES ('bad','host','1',ARRAY['html'],clock_timestamp(),clock_timestamp())
                """));
            Assert.That(invalidRoles!.SqlState, Is.EqualTo("23514"));
        });
    }

    private static async Task InDatabase(Func<string, Task> action)
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        var name = "derp_scheduling_migration_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin)) await create.ExecuteNonQueryAsync();
        try { settings.Database = name; await action(settings.ConnectionString); }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
