using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Modules;
using DERP.Abstractions.Scheduling;
using DERP.Host.Runtime;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace DERP.Scheduling.Tests;

[NonParallelizable]
public sealed class QuartzRuntimeTests
{
    [Test]
    public async Task Persistent_manual_requests_run_only_in_scheduler_with_system_identity_and_no_schedule_overlap()
    {
        await InDatabase(async connection =>
        {
            var counter = new Counter();
            var schedule = Guid.NewGuid();
            var first = Guid.NewGuid();
            var second = Guid.NewGuid();
            await using var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling", connection));
            var revision = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                (id,job_key,name,cron_expression,time_zone_id,is_enabled,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({schedule},'test.inspect','Inspect','0/1 * * * * ?','UTC',false,jsonb_build_object(),'Skip',{revision},'admin','admin')
                """);
            foreach (var execution in new[] { first, second })
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO scheduling.job_executions
                    (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,schedule_revision,request_id,request_fingerprint)
                    VALUES ({execution},{schedule},'test.inspect','Manual','initiating-admin',clock_timestamp(),'Pending',
                        jsonb_build_object(),'UTC',{revision},{Guid.NewGuid()},{new string('a',64)})
                    """);
            Assert.That(await db.Executions.CountAsync(e => e.Status == JobExecutionStatus.Pending), Is.EqualTo(2));
            using var host = BuildHost(connection, counter);
            await host.StartAsync();
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (await db.Executions.CountAsync(e => e.Status == JobExecutionStatus.Succeeded, deadline.Token) < 2)
                {
                    var failures = await db.Executions.AsNoTracking().Where(e => e.Status == JobExecutionStatus.Failed).ToListAsync(deadline.Token);
                    Assert.That(failures, Is.Empty, string.Join(',', failures.Select(f => f.ErrorMessage)));
                    await Task.Delay(50, deadline.Token);
                }
                Assert.That(counter.Completed, Is.EqualTo(2));
                Assert.That(counter.MaximumConcurrency, Is.EqualTo(1));
                foreach (var execution in await db.Executions.AsNoTracking().ToListAsync())
                {
                    Assert.That(execution.RuntimeInstanceId, Is.Not.Empty);
                    Assert.That(execution.TraceId, Has.Length.EqualTo(32));
                    using var summary = JsonDocument.Parse(execution.Result!);
                    Assert.That(summary.RootElement.GetProperty("actor").GetString(), Is.EqualTo("scheduler-system"));
                    Assert.That(summary.RootElement.GetProperty("requestedBy").GetString(), Is.EqualTo("initiating-admin"));
                }
                using var scope = host.Services.CreateScope();
                _ = await scope.ServiceProvider.GetRequiredService<SchedulingExecutionStore>().Schedules(Guid.NewGuid(), default);
            }
            finally { await host.StopAsync(); }
            using var restarted = BuildHost(connection, counter);
            await restarted.StartAsync();
            try
            {
                await Task.Delay(500);
                Assert.That(counter.Completed, Is.EqualTo(2), "Terminal manual executions must never be replayed at restart.");
            }
            finally { await restarted.StopAsync(); }
        });
    }

    [Test]
    public async Task Cron_reconciliation_observes_durable_pause_resume_and_revision_changes()
    {
        await InDatabase(async connection =>
        {
            await using var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling", connection));
            var schedule = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                (id,job_key,name,cron_expression,time_zone_id,is_enabled,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({schedule},'test.inspect','Inspect','0/1 * * * * ?','UTC',true,jsonb_build_object(),'Skip',{Guid.NewGuid()},'admin','admin')
                """);
            using var host = BuildHost(connection, new Counter());
            await host.StartAsync();
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                while (!await db.Executions.AnyAsync(e => e.Status == JobExecutionStatus.Succeeded, deadline.Token))
                    await Task.Delay(50, deadline.Token);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE scheduling.job_schedules SET is_enabled=false, revision={Guid.NewGuid()},updated_at=clock_timestamp() WHERE id={schedule}
                    """, deadline.Token);
                await Task.Delay(TimeSpan.FromSeconds(6), deadline.Token);
                var paused = await db.Executions.CountAsync(deadline.Token);
                await Task.Delay(TimeSpan.FromSeconds(2), deadline.Token);
                Assert.That(await db.Executions.CountAsync(deadline.Token), Is.EqualTo(paused));
                var resumedRevision = Guid.NewGuid();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE scheduling.job_schedules SET is_enabled=true, revision={resumedRevision},updated_at=clock_timestamp() WHERE id={schedule}
                    """, deadline.Token);
                while (!await db.Executions.AnyAsync(e => e.ScheduleRevision == resumedRevision && e.Status == JobExecutionStatus.Succeeded, deadline.Token))
                    await Task.Delay(50, deadline.Token);
            }
            finally { await host.StopAsync(); }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Feature_revalidation_and_graceful_shutdown_record_durable_outcomes(bool enabled)
    {
        await InDatabase(async connection =>
        {
            await using var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling", connection));
            var schedule = Guid.NewGuid(); var revision = Guid.NewGuid(); var execution = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                (id,job_key,name,cron_expression,time_zone_id,is_enabled,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({schedule},'test.inspect','Inspect','0/1 * * * * ?','UTC',false,jsonb_build_object(),'Skip',{revision},'admin','admin');
                INSERT INTO scheduling.job_executions
                (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,schedule_revision,request_id,request_fingerprint)
                VALUES ({execution},{schedule},'test.inspect','Manual','admin',clock_timestamp(),'Pending',
                    jsonb_build_object(),'UTC',{revision},{Guid.NewGuid()},{new string('a',64)});
                """);
            using var host = BuildHost(connection, new Counter { Delay = TimeSpan.FromSeconds(20) }, enabled);
            await host.StartAsync();
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var desired = enabled ? JobExecutionStatus.Running : JobExecutionStatus.Failed;
                while (!await db.Executions.AnyAsync(e => e.Id == execution && e.Status == desired, deadline.Token))
                    await Task.Delay(50, deadline.Token);
            }
            finally { await host.StopAsync(); }
            var row = await db.Executions.AsNoTracking().SingleAsync(e => e.Id == execution);
            Assert.That(row.Status, Is.EqualTo(enabled ? JobExecutionStatus.Cancelled : JobExecutionStatus.Failed));
            Assert.That(row.CompletedAt, Is.Not.Null);
        });
    }

    [Test]
    public async Task Lost_terminal_outcomes_are_interrupted_without_replay_while_live_native_fires_remain_owned()
    {
        await InDatabase(async connection =>
        {
            await using var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling", connection));
            var schedule = Guid.NewGuid(); var revision = Guid.NewGuid(); var lost = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                (id,job_key,name,cron_expression,time_zone_id,is_enabled,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({schedule},'test.inspect','Lost outcome','0/1 * * * * ?','UTC',false,jsonb_build_object(),'Skip',{revision},'admin','admin');
                INSERT INTO scheduling.job_executions
                (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,schedule_revision,request_id,request_fingerprint)
                VALUES ({lost},{schedule},'test.inspect','Manual','admin',clock_timestamp(),'Pending',
                    jsonb_build_object(),'UTC',{revision},{Guid.NewGuid()},{new string('a',64)});
                """);
            var store = new SchedulingExecutionStore(db);
            // Model the durable boundary after Quartz completion but before a successful history write.
            Assert.That(await store.Claim(lost, Guid.NewGuid(), "previous-process", "completed-native-fire", new string('b',32), default), Is.True);
            var counter = new Counter { Delay = TimeSpan.FromSeconds(20) };
            using var host = BuildHost(connection, counter);
            await host.StartAsync();
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                while (!await db.Executions.AnyAsync(e => e.Id == lost && e.Status == JobExecutionStatus.Interrupted, deadline.Token))
                    await Task.Delay(50, deadline.Token);
                Assert.That(counter.Completed, Is.Zero, "Unknown business effects must never be replayed.");
                var next = Guid.NewGuid();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO scheduling.job_executions
                    (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,schedule_revision,request_id,request_fingerprint)
                    VALUES ({next},{schedule},'test.inspect','Manual','admin',clock_timestamp(),'Pending',
                        jsonb_build_object(),'UTC',{revision},{Guid.NewGuid()},{new string('a',64)});
                    """, deadline.Token);
                while (!await db.Executions.AnyAsync(e => e.Id == next && e.Status == JobExecutionStatus.Running, deadline.Token))
                    await Task.Delay(50, deadline.Token);
                await Task.Delay(TimeSpan.FromSeconds(6), deadline.Token); // Cross another reconciliation tick.
                Assert.That((await db.Executions.AsNoTracking().SingleAsync(e => e.Id == next, deadline.Token)).Status,
                    Is.EqualTo(JobExecutionStatus.Running), "A live native fire must not be interrupted by reconciliation.");
                Assert.That(await store.InterruptUnowned(lost, "different-fire", deadline.Token), Is.Zero);
                Assert.That(counter.MaximumConcurrency, Is.EqualTo(1));
            }
            finally { await host.StopAsync(); }
            Assert.That((await db.Executions.AsNoTracking().SingleAsync(e => e.Id == lost)).Status, Is.EqualTo(JobExecutionStatus.Interrupted));
            Assert.That(counter.Completed, Is.Zero);
        });
    }

    private static IHost BuildHost(string connection, Counter counter, bool featureEnabled = true)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = "Development", ContentRootPath = Path.Combine(root!.FullName, "src/hosts/DERP.Host")
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connection, ["Runtime:Roles"] = "scheduler",
            ["Scheduling:Features:test-job"] = featureEnabled.ToString(),
            ["Scheduling:Worker:AllowedOperations:0"] = "scheduling.workers.run",
            ["Scheduling:Worker:AllowedOperations:1"] = "ReadTestJob"
        });
        var runtime = RuntimeOptions.Read(builder.Configuration, "Development");
        SharedApplicationServices.Add(builder.Services, builder.Configuration, builder.Environment, runtime);
        var definition = new JobDefinition
        {
            Key = "test.inspect", Module = "test", Name = "Inspect", Description = "A scoped authorized diagnostic test.",
            AllowManualExecution = true, AllowsGlobalExecution = true, RequiredOperations = ["ReadTestJob"], RequiredFeatures = ["test-job"]
        };
        builder.Services.AddSingleton(new JobRegistry([new ModuleDefinition("test", "DERP.Scheduling.Tests", "Test", "Test", "platform")
        { ScheduledJobs = ScheduledJobs.Define(jobs => jobs.Register<InspectJob>(definition)) }]));
        builder.Services.AddScoped<InspectJob>();
        builder.Services.AddSingleton(counter);
        new RuntimeComposer(runtime).ConfigureServices(builder.Services, builder.Configuration);
        var host = builder.Build();
        // Quartz 3 has a process-global logging bridge; each in-process test host needs its live factory.
        Quartz.Logging.LogContext.SetCurrentLogProvider(host.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());
        return host;
    }

    public sealed class Counter
    {
        public int Active;
        public int Completed;
        public int MaximumConcurrency;
        public TimeSpan Delay = TimeSpan.FromMilliseconds(150);
    }
    public sealed class InspectJob(ICurrentActor actor, IOperationAuthorizer authorizer, Counter counter) : IScheduledJob
    {
        public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
        {
            Assert.That(await authorizer.IsAllowed("ReadTestJob", Guid.NewGuid(), cancellationToken), Is.True);
            Assert.That(await authorizer.IsAllowed("UnconfiguredOperation", Guid.NewGuid(), cancellationToken), Is.False);
            var active = Interlocked.Increment(ref counter.Active);
            counter.MaximumConcurrency = Math.Max(active, counter.MaximumConcurrency);
            try
            {
                await Task.Delay(counter.Delay, cancellationToken);
                context.RecordResult(JsonSerializer.SerializeToElement(new { actor = actor.ActorId, requestedBy = context.RequestedBy }));
                Interlocked.Increment(ref counter.Completed);
            }
            finally { Interlocked.Decrement(ref counter.Active); }
        }
    }

    private static async Task InDatabase(Func<string, Task> action)
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "postgres" };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        var name = "derp_quartz_test_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin)) await create.ExecuteNonQueryAsync();
        try
        {
            settings.Database = name;
            await using (var db = new SchedulingDbContext(ModuleContexts.Options<SchedulingDbContext>("scheduling", settings.ConnectionString)))
                await db.Database.MigrateAsync();
            await action(settings.ConnectionString);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{name}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
