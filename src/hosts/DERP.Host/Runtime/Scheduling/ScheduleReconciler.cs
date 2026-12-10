using DERP.Abstractions.Scheduling;
using DERP.Scheduling;
using Npgsql;
using Quartz;

namespace DERP.Host.Runtime.Scheduling;

public sealed class ScheduleReconciler(ISchedulerFactory schedulers, IServiceScopeFactory scopes, NpgsqlDataSource source,
    JobRegistry registry) : BackgroundService
{
    public const string Group = "derp-schedules";
    private Guid? after;
    public static JobKey JobKey(Guid schedule) => new(schedule.ToString("D"), Group);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await Reconcile(stoppingToken); }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    // Never log exception messages/SQL/parameters as operator diagnostics.
                    Serilog.Log.Error("Schedule reconciliation failed ({Category}); administrative intent remains durable.", error.GetType().Name);
                }
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    internal async Task Reconcile(CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var acquire = new NpgsqlCommand("SELECT pg_try_advisory_lock(7823,110)", connection);
        if (await acquire.ExecuteScalarAsync(ct) is not true) return;
        try
        {
            var scheduler = await schedulers.GetScheduler(ct);
            await using var scope = scopes.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<SchedulingExecutionStore>();
            var availability = scope.ServiceProvider.GetRequiredService<JobAvailability>();
            await RecoverUnownedOutcomes(connection, scheduler.SchedulerName, store, ct);
            var schedules = await store.Schedules(after, ct);
            foreach (var schedule in schedules)
            {
                var cronKey = new TriggerKey("cron:" + schedule.Id, Group);
                var definition = registry.Definitions.SingleOrDefault(d => d.Key == schedule.JobKey);
                var enabled = definition is not null && schedule.IsEnabled && definition.RequiredFeatures.All(availability.IsFeatureEnabled);
                await EnsureJob(scheduler, schedule.Id, ct);
                var existing = await scheduler.GetTrigger(cronKey, ct);
                if (!enabled)
                {
                    if (existing is not null) await scheduler.PauseTrigger(cronKey, ct);
                    continue;
                }
                var currentRevision = existing?.JobDataMap.TryGetValue("revision", out var storedRevision) == true ? storedRevision as string : null;
                if (currentRevision != schedule.Revision.ToString("D"))
                {
                    var trigger = TriggerBuilder.Create().WithIdentity(cronKey).ForJob(JobKey(schedule.Id))
                        .UsingJobData("revision", schedule.Revision.ToString("D"))
                        .WithCronSchedule(schedule.CronExpression, cron =>
                        {
                            cron.InTimeZone(TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId));
                            if (schedule.MisfirePolicy == JobMisfirePolicy.Skip) cron.WithMisfireHandlingInstructionDoNothing();
                            else cron.WithMisfireHandlingInstructionFireAndProceed();
                        }).Build();
                    if (existing is null) await scheduler.ScheduleJob(trigger, ct);
                    else await scheduler.RescheduleJob(cronKey, trigger, ct);
                }
                else await scheduler.ResumeTrigger(cronKey, ct);
            }
            after = schedules.Count == 100 ? schedules[^1].Id : null;
            foreach (var execution in await store.Pending(ct))
            {
                await EnsureJob(scheduler, execution.ScheduleId, ct);
                var triggerKey = new TriggerKey("manual:" + execution.Id, Group);
                if (!await scheduler.CheckExists(triggerKey, ct))
                    await scheduler.ScheduleJob(TriggerBuilder.Create().WithIdentity(triggerKey).ForJob(JobKey(execution.ScheduleId))
                        .UsingJobData("executionId", execution.Id.ToString("D")).StartNow().Build(), ct);
            }
        }
        finally
        {
            using var releaseTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(7823,110)", connection);
            try { await release.ExecuteNonQueryAsync(releaseTimeout.Token); }
            catch { await connection.CloseAsync(); } // A broken connection cannot retain a session lock.
        }
    }

    private static async Task RecoverUnownedOutcomes(NpgsqlConnection connection, string schedulerName,
        SchedulingExecutionStore store, CancellationToken ct)
    {
        // A completed Quartz callback can lose its terminal DERP write during an outage. A fire ID
        // is committed before invocation and is never reused. Its absence is durable ownership
        // evidence; an expired administrative heartbeat is not. Never replay ambiguous work.
        await using var command = new NpgsqlCommand("""
            SELECT e.id,e.quartz_fire_instance_id FROM scheduling.job_executions e
            WHERE e.status='Running' AND NOT EXISTS (
                SELECT 1 FROM quartz.qrtz_fired_triggers f
                WHERE f.sched_name=@scheduler AND f.entry_id=e.quartz_fire_instance_id)
            ORDER BY e.started_at,e.id LIMIT 100
            """, connection);
        command.Parameters.AddWithValue("scheduler", schedulerName);
        var unowned = new List<(Guid Id, string FireId)>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) unowned.Add((reader.GetGuid(0), reader.GetString(1)));
        foreach (var execution in unowned)
            await store.InterruptUnowned(execution.Id, execution.FireId, ct);
    }

    private static async Task EnsureJob(IScheduler scheduler, Guid schedule, CancellationToken ct)
    {
        var key = JobKey(schedule);
        if (!await scheduler.CheckExists(key, ct))
            await scheduler.AddJob(JobBuilder.Create<QuartzScheduledJob>().WithIdentity(key)
                .StoreDurably().RequestRecovery().Build(), replace: false, cancellationToken: ct);
    }
}
