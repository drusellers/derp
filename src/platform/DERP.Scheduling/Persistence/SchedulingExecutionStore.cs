using DERP.Abstractions.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DERP.Scheduling;

/// <summary>Trusted runtime boundary; not an administrative operation or generic job dispatcher.</summary>
internal sealed class SchedulingExecutionStore(SchedulingDbContext db)
{
    public Task<List<JobSchedule>> Schedules(Guid? after, CancellationToken ct) => db.Schedules.AsNoTracking()
        .Where(s => after == null || s.Id.CompareTo(after.Value) > 0).OrderBy(s => s.Id).Take(100).ToListAsync(ct);
    public Task<List<JobExecution>> Pending(CancellationToken ct) => db.Executions.AsNoTracking()
        .Where(e => e.Status == JobExecutionStatus.Pending && e.TriggerType == JobTriggerType.Manual)
        .OrderBy(e => e.ScheduledAt).ThenBy(e => e.Id).Take(100).ToListAsync(ct);
    public Task<JobSchedule?> Schedule(Guid id, CancellationToken ct) => db.Schedules.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct);
    public Task<JobExecution?> Execution(Guid id, CancellationToken ct) => db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);

    public async Task<JobExecution?> AdmitCron(Guid scheduleId, Guid revision, DateTimeOffset scheduledAt, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO scheduling.job_executions
                (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,company_id,schedule_revision)
            SELECT {id},id,job_key,'Cron','scheduler-system',{scheduledAt},'Pending',parameters,time_zone_id,company_id,revision
            FROM scheduling.job_schedules WHERE id={scheduleId} AND revision={revision} AND is_enabled
            ON CONFLICT (schedule_id,scheduled_at) WHERE trigger_type='Cron' DO NOTHING
            """, ct);
        return await db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.ScheduleId == scheduleId &&
            e.TriggerType == JobTriggerType.Cron && e.ScheduledAt == scheduledAt, ct);
    }

    public async Task<bool> Claim(Guid id, Guid token, string instance, string fireId, string trace, CancellationToken ct)
    {
        try
        {
            return await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE scheduling.job_executions e SET status='Running',started_at=clock_timestamp(),
                    runtime_instance_id={instance},execution_token={token},quartz_fire_instance_id={fireId},trace_id={trace}
                WHERE e.id={id} AND e.status='Pending'
                  AND NOT EXISTS (SELECT 1 FROM scheduling.job_executions busy WHERE busy.schedule_id=e.schedule_id AND busy.status='Running')
                """, ct) == 1;
        }
        catch (Npgsql.PostgresException error) when (error.SqlState == "23505") { return false; }
    }

    public async Task<bool> Owns(Guid id, Guid token, CancellationToken ct) => await db.Executions.AsNoTracking()
        .AnyAsync(e => e.Id == id && e.ExecutionToken == token && e.Status == JobExecutionStatus.Running, ct);

    public Task<int> Complete(Guid id, Guid token, JobExecutionStatus status, string? error, string? result, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE scheduling.job_executions SET status={status.ToString()},completed_at=clock_timestamp(),error_message={error},result=CAST({result} AS jsonb)
            WHERE id={id} AND status='Running' AND execution_token={token}
            """, ct);

    public Task<int> RejectPending(Guid id, string category, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE scheduling.job_executions SET status='Failed',completed_at=clock_timestamp(),error_message={category}
            WHERE id={id} AND status='Pending'
            """, ct);

    // Adapter supplies durable native fire-record absence, never heartbeat expiry. The fire ID
    // predicate also prevents a stale observation from changing any other execution ownership.
    public Task<int> InterruptUnowned(Guid id, string fireId, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE scheduling.job_executions SET status='Interrupted',completed_at=clock_timestamp(),
            error_message='quartz-fire-ownership-ended; business effects may be unknown'
        WHERE id={id} AND status='Running' AND quartz_fire_instance_id={fireId}
        """, ct);

    // Only invoked by a Quartz recovery callback for this schedule. Never infer ownership loss from runtime heartbeats.
    public Task<int> Interrupt(Guid scheduleId, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE scheduling.job_executions SET status='Interrupted',completed_at=clock_timestamp(),error_message='quartz-cluster-recovery; business effects may be unknown'
        WHERE schedule_id={scheduleId} AND status='Running'
        """, ct);
}
