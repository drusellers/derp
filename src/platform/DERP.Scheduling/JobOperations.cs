using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DERP.Scheduling;

public sealed record JobPage<T>(IReadOnlyList<T> Rows, int Limit, int Offset);
public sealed record JobDefinitionDetail(JobDefinition Definition, JsonElement ParameterSchema);
public sealed record SaveJobSchedule(Guid Id, string JobKey, string Name, string CronExpression, string TimeZoneId,
    bool IsEnabled, Guid? CompanyId, JsonElement Parameters, JobMisfirePolicy MisfirePolicy = JobMisfirePolicy.Skip, Guid? ExpectedRevision = null);
public sealed record ControlJobSchedule(Guid Id, Guid ExpectedRevision);
public sealed record RunJobSchedule(Guid ScheduleId, Guid RequestId);
public sealed record JobRunReceipt(Guid ExecutionId, Guid ScheduleId, JobExecutionStatus Status);
public sealed record ScheduleSnapshot(Guid Id, string JobKey, string Name, string CronExpression, string TimeZoneId, bool IsEnabled,
    Guid? CompanyId, JsonElement Parameters, JobMisfirePolicy MisfirePolicy, Guid Revision, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record ExecutionSnapshot(Guid Id, Guid ScheduleId, string JobKey, string? RuntimeInstanceId, JobTriggerType TriggerType,
    string RequestedBy, DateTimeOffset ScheduledAt, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt, JobExecutionStatus Status,
    Guid? CompanyId, JsonElement Parameters, string? ErrorMessage, string? TraceId, JsonElement? Result);

public sealed class JobCatalog(JobRegistry registry, IOperationAuthorizer authorizer)
{
    public async Task<JobPage<JobDefinition>> List(int limit = 50, int offset = 0, CancellationToken ct = default)
    {
        await Require(ct); JobOperations.Bounds(limit, offset);
        return new(registry.Definitions.Skip(offset).Take(limit).ToArray(), limit, offset);
    }
    public async Task<JobDefinitionDetail> Describe(string key, CancellationToken ct = default)
    {
        await Require(ct);
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200) throw new ArgumentException("Invalid job key.");
        return new(registry.Get(key).Definition, registry.ParameterSchema(key));
    }
    private async Task Require(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("scheduling.definitions.read", Guid.Empty, ct)) throw new UnauthorizedAccessException();
    }
}

/// <summary>Shared administration only: intent and durable requests. Never executes scheduled jobs or starts Quartz.</summary>
public sealed class JobOperations(SchedulingDbContext db, JobRegistry registry, JobAvailability availability,
    IJobCompanyBinding companies, ICurrentActor actor, IOperationAuthorizer authorizer) : IJobScheduler
{
    public async Task<JobPage<ScheduleSnapshot>> ListSchedules(int limit = 50, int offset = 0, string? jobKey = null, CancellationToken ct = default)
    {
        await Require("scheduling.schedules.read", Guid.Empty, ct); Bounds(limit, offset);
        if (jobKey?.Length > 200) throw new ArgumentException("Invalid job key.");
        var rows = await db.Schedules.AsNoTracking().Where(s => jobKey == null || s.JobKey == jobKey)
            .OrderBy(s => s.Name).ThenBy(s => s.Id).Skip(offset).Take(limit).ToListAsync(ct);
        var result = new List<ScheduleSnapshot>();
        foreach (var row in rows)
            if (await authorizer.IsAllowed("scheduling.schedules.read", row.Id, ct))
            { await companies.RequireCompatible(row.CompanyId, ct); result.Add(Snapshot(row)); }
        return new(result.AsReadOnly(), limit, offset);
    }
    public async Task<ScheduleSnapshot> GetSchedule(Guid id, CancellationToken ct = default)
    {
        await Require("scheduling.schedules.read", id, ct);
        var row = await Schedule(id, ct); await companies.RequireCompatible(row.CompanyId, ct); return Snapshot(row);
    }
    public async Task<ScheduleSnapshot> Save(SaveJobSchedule request, CancellationToken ct = default)
    {
        await Require("scheduling.schedules.manage", request.Id, ct); ValidateActor();
        if (request.Id == Guid.Empty || request.ExpectedRevision == Guid.Empty || string.IsNullOrWhiteSpace(request.Name)
            || request.Name.Length > 200 || request.Name.Any(char.IsControl)) throw new ArgumentException("Use nonempty identities and a bounded schedule name.");
        ScheduleValidation.Validate(request.CronExpression, request.TimeZoneId, request.MisfirePolicy);
        var definition = registry.Get(request.JobKey).Definition;
        registry.ValidateParameters(request.JobKey, request.Parameters);
        await availability.Require(definition, request.CompanyId, authorizer, false, ct);
        var revision = Guid.NewGuid();
        int changed;
        if (request.ExpectedRevision is null)
            changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO scheduling.job_schedules
                  (id,job_key,name,cron_expression,time_zone_id,is_enabled,company_id,parameters,misfire_policy,revision,created_by,updated_by)
                VALUES ({request.Id},{request.JobKey},{request.Name.Trim()},{request.CronExpression},{request.TimeZoneId},{request.IsEnabled},
                  {request.CompanyId},CAST({request.Parameters.GetRawText()} AS jsonb),{request.MisfirePolicy.ToString()},{revision},{actor.ActorId},{actor.ActorId})
                ON CONFLICT (id) DO NOTHING
                """, ct);
        else
        {
            var previous = await Schedule(request.Id, ct); await companies.RequireCompatible(previous.CompanyId, ct);
            changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE scheduling.job_schedules SET name={request.Name.Trim()},cron_expression={request.CronExpression},time_zone_id={request.TimeZoneId},
                  is_enabled={request.IsEnabled},company_id={request.CompanyId},parameters=CAST({request.Parameters.GetRawText()} AS jsonb),
                  misfire_policy={request.MisfirePolicy.ToString()},revision={revision},updated_by={actor.ActorId},updated_at=clock_timestamp()
                WHERE id={request.Id} AND revision={request.ExpectedRevision} AND job_key={request.JobKey}
                """, ct);
        }
        if (changed != 1) throw new DbUpdateConcurrencyException("Schedule changed or its identity/job key conflicts. Reload before retrying.");
        return Snapshot(await Schedule(request.Id, ct));
    }
    public Task<ScheduleSnapshot> Pause(ControlJobSchedule request, CancellationToken ct = default) => Enabled(request, false, ct);
    public Task<ScheduleSnapshot> Resume(ControlJobSchedule request, CancellationToken ct = default) => Enabled(request, true, ct);
    private async Task<ScheduleSnapshot> Enabled(ControlJobSchedule request, bool enabled, CancellationToken ct)
    {
        await Require("scheduling.schedules.manage", request.Id, ct); ValidateActor();
        if (request.ExpectedRevision == Guid.Empty) throw new ArgumentException("Expected revision is required.");
        var row = await Schedule(request.Id, ct); await companies.RequireCompatible(row.CompanyId, ct);
        if (enabled)
        {
            registry.ValidateParameters(row.JobKey, JsonSerializer.Deserialize<JsonElement>(row.Parameters));
            await availability.Require(registry.Get(row.JobKey).Definition, row.CompanyId, authorizer, false, ct);
        }
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE scheduling.job_schedules SET is_enabled={enabled},revision={Guid.NewGuid()},updated_by={actor.ActorId},updated_at=clock_timestamp()
            WHERE id={request.Id} AND revision={request.ExpectedRevision}
            """, ct);
        if (count != 1) throw new DbUpdateConcurrencyException();
        return Snapshot(await Schedule(request.Id, ct));
    }
    public async Task<JobRunReceipt> Run(RunJobSchedule request, CancellationToken ct = default)
    {
        await Require("scheduling.schedules.run", request.ScheduleId, ct); ValidateActor();
        if (request.RequestId == Guid.Empty) throw new ArgumentException("A stable execution request UUID is required.");
        var schedule = await Schedule(request.ScheduleId, ct); await companies.RequireCompatible(schedule.CompanyId, ct);
        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"run|{request.ScheduleId:D}|{actor.ActorId}")));
        var previous = await db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.RequestId == request.RequestId, ct);
        if (previous is not null) return Receipt(previous);
        var definition = registry.Get(schedule.JobKey).Definition;
        if (!definition.AllowManualExecution) throw new UnauthorizedAccessException("Manual execution is disabled for this job.");
        registry.ValidateParameters(schedule.JobKey, JsonSerializer.Deserialize<JsonElement>(schedule.Parameters));
        await availability.Require(definition, schedule.CompanyId, authorizer, false, ct);
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO scheduling.job_executions
              (id,schedule_id,job_key,trigger_type,requested_by,scheduled_at,status,parameters,time_zone_id,company_id,schedule_revision,request_id,request_fingerprint)
            VALUES ({id},{schedule.Id},{schedule.JobKey},'Manual',{actor.ActorId},clock_timestamp(),'Pending',CAST({schedule.Parameters} AS jsonb),
              {schedule.TimeZoneId},{schedule.CompanyId},{schedule.Revision},{request.RequestId},{fingerprint})
            ON CONFLICT (request_id) WHERE request_id IS NOT NULL DO NOTHING
            """, ct);
        return Receipt(await db.Executions.AsNoTracking().SingleAsync(e => e.RequestId == request.RequestId, ct));
        JobRunReceipt Receipt(JobExecution row)
        {
            if (row.RequestFingerprint != fingerprint) throw new InvalidOperationException("Request UUID belongs to another actor or schedule.");
            return new(row.Id, row.ScheduleId, row.Status);
        }
    }
    public async Task<JobPage<ExecutionSnapshot>> ListExecutions(int limit = 50, int offset = 0, Guid? scheduleId = null, CancellationToken ct = default)
    {
        await Require("scheduling.executions.read", Guid.Empty, ct); Bounds(limit, offset);
        var rows = await db.Executions.AsNoTracking().Where(e => scheduleId == null || e.ScheduleId == scheduleId)
            .OrderByDescending(e => e.ScheduledAt).ThenBy(e => e.Id).Skip(offset).Take(limit).ToListAsync(ct);
        var result = new List<ExecutionSnapshot>();
        foreach (var row in rows)
            if (await authorizer.IsAllowed("scheduling.executions.read", row.Id, ct))
            { await companies.RequireCompatible(row.CompanyId, ct); result.Add(Snapshot(row)); }
        return new(result.AsReadOnly(), limit, offset);
    }
    public async Task<ExecutionSnapshot> GetExecution(Guid id, CancellationToken ct = default)
    {
        await Require("scheduling.executions.read", id, ct);
        var row = await db.Executions.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException();
        await companies.RequireCompatible(row.CompanyId, ct); return Snapshot(row);
    }
    async Task IJobScheduler.TriggerAsync(JobScheduleId id, CancellationToken ct) => await Run(new(id.Value, Guid.NewGuid()), ct);
    async Task IJobScheduler.PauseAsync(JobScheduleId id, CancellationToken ct) => await Pause(new(id.Value, (await GetSchedule(id.Value, ct)).Revision), ct);
    async Task IJobScheduler.ResumeAsync(JobScheduleId id, CancellationToken ct) => await Resume(new(id.Value, (await GetSchedule(id.Value, ct)).Revision), ct);
    private Task<JobSchedule> Schedule(Guid id, CancellationToken ct) => LoadSchedule(id, ct);
    private async Task<JobSchedule> LoadSchedule(Guid id, CancellationToken ct) =>
        await db.Schedules.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new KeyNotFoundException("Schedule was not found.");
    private async Task Require(string permission, Guid id, CancellationToken ct)
    { if (!await authorizer.IsAllowed(permission, id, ct)) throw new UnauthorizedAccessException(); }
    private void ValidateActor()
    { if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200 || actor.ActorId.Any(char.IsControl)) throw new ArgumentException("A bounded audit actor is required."); }
    internal const int MaxListOffset = 100000;
    internal static void Bounds(int limit, int offset)
    { if (limit is < 1 or > 100 || offset is < 0 or > MaxListOffset) throw new ArgumentException("Limit 1–100; offset 0–100000."); }
    private static ScheduleSnapshot Snapshot(JobSchedule s) => new(s.Id,s.JobKey,s.Name,s.CronExpression,s.TimeZoneId,s.IsEnabled,s.CompanyId,
        JsonSerializer.Deserialize<JsonElement>(s.Parameters),s.MisfirePolicy,s.Revision,s.CreatedAt,s.UpdatedAt);
    private static ExecutionSnapshot Snapshot(JobExecution e) => new(e.Id,e.ScheduleId,e.JobKey,e.RuntimeInstanceId,e.TriggerType,e.RequestedBy,
        e.ScheduledAt,e.StartedAt,e.CompletedAt,e.Status,e.CompanyId,JsonSerializer.Deserialize<JsonElement>(e.Parameters),e.ErrorMessage,e.TraceId,
        e.Result is null ? null : JsonSerializer.Deserialize<JsonElement>(e.Result));
}
