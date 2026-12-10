using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Scheduling;

/// <summary>Read models and explicit deployment schema. Guarded native PostgreSQL operations own mutations.</summary>
public sealed class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "scheduling";
    protected override string? DefaultSchema => Schema;
    public DbSet<JobSchedule> Schedules => Set<JobSchedule>();
    public DbSet<JobExecution> Executions => Set<JobExecution>();

    protected override void ConfigureModel(ModelBuilder model)
    {
        var schedule = model.Entity<JobSchedule>();
        schedule.ToTable("job_schedules", table =>
        {
            table.HasCheckConstraint("ck_schedule_identity", "id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision <> '00000000-0000-0000-0000-000000000000'::uuid AND length(job_key) BETWEEN 1 AND 200 AND length(name) BETWEEN 1 AND 200 AND length(cron_expression) BETWEEN 1 AND 200 AND length(time_zone_id) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_schedule_parameters", "jsonb_typeof(parameters) = 'object' AND octet_length(parameters::text) <= 16384");
            table.HasCheckConstraint("ck_schedule_policy", "misfire_policy IN ('Skip', 'FireOnce') AND (company_id IS NULL OR company_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
            table.HasCheckConstraint("ck_schedule_audit", "length(created_by) BETWEEN 1 AND 200 AND length(updated_by) BETWEEN 1 AND 200 AND updated_at >= created_at");
        });
        schedule.HasKey(s => s.Id);
        schedule.Property(s => s.Id).ValueGeneratedNever();
        schedule.Property(s => s.JobKey).HasMaxLength(200);
        schedule.Property(s => s.Name).HasMaxLength(200);
        schedule.Property(s => s.CronExpression).HasMaxLength(200);
        schedule.Property(s => s.TimeZoneId).HasMaxLength(200);
        schedule.Property(s => s.Parameters).HasColumnType("jsonb");
        schedule.Property(s => s.MisfirePolicy).HasConversion<string>().HasMaxLength(30);
        schedule.Property(s => s.Revision).IsConcurrencyToken();
        schedule.Property(s => s.CreatedBy).HasMaxLength(200);
        schedule.Property(s => s.UpdatedBy).HasMaxLength(200);
        schedule.Property(s => s.CreatedAt).HasDefaultValueSql("clock_timestamp()");
        schedule.Property(s => s.UpdatedAt).HasDefaultValueSql("clock_timestamp()");
        schedule.HasIndex(s => new { s.JobKey, s.Id });
        schedule.HasIndex(s => new { s.CompanyId, s.Id });

        var execution = model.Entity<JobExecution>();
        execution.ToTable("job_executions", table =>
        {
            table.HasCheckConstraint("ck_execution_identity", "id <> '00000000-0000-0000-0000-000000000000'::uuid AND schedule_revision <> '00000000-0000-0000-0000-000000000000'::uuid AND length(job_key) BETWEEN 1 AND 200 AND length(requested_by) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_execution_status", "status IN ('Pending','Running','Succeeded','Failed','Cancelled','Interrupted')");
            table.HasCheckConstraint("ck_execution_completion", "(status IN ('Pending','Running')) = (completed_at IS NULL) AND (completed_at IS NULL OR completed_at >= COALESCE(started_at, scheduled_at))");
            table.HasCheckConstraint("ck_execution_running", "status <> 'Running' OR (started_at IS NOT NULL AND runtime_instance_id IS NOT NULL AND execution_token IS NOT NULL AND quartz_fire_instance_id IS NOT NULL)");
            table.HasCheckConstraint("ck_execution_request", "((trigger_type = 'Manual' AND request_id IS NOT NULL AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND length(request_fingerprint) = 64) OR (trigger_type = 'Cron' AND request_id IS NULL AND request_fingerprint IS NULL)) IS TRUE");
            table.HasCheckConstraint("ck_execution_parameters", "jsonb_typeof(parameters) = 'object' AND octet_length(parameters::text) <= 16384");
            table.HasCheckConstraint("ck_execution_result", "result IS NULL OR (jsonb_typeof(result) = 'object' AND octet_length(result::text) <= 4096)");
            table.HasCheckConstraint("ck_execution_company", "company_id IS NULL OR company_id <> '00000000-0000-0000-0000-000000000000'::uuid");
        });
        execution.HasKey(e => e.Id);
        execution.Property(e => e.Id).ValueGeneratedNever();
        execution.Property(e => e.JobKey).HasMaxLength(200);
        execution.Property(e => e.RuntimeInstanceId).HasMaxLength(200);
        execution.Property(e => e.TriggerType).HasConversion<string>().HasMaxLength(30);
        execution.Property(e => e.Status).HasConversion<string>().HasMaxLength(30);
        execution.Property(e => e.RequestedBy).HasMaxLength(200);
        execution.Property(e => e.Parameters).HasColumnType("jsonb");
        execution.Property(e => e.Result).HasColumnType("jsonb");
        execution.Property(e => e.ErrorMessage).HasMaxLength(500);
        execution.Property(e => e.TraceId).HasMaxLength(32);
        execution.Property(e => e.TimeZoneId).HasMaxLength(200);
        execution.Property(e => e.RequestFingerprint).HasMaxLength(64);
        execution.Property(e => e.QuartzFireInstanceId).HasMaxLength(200);
        execution.HasOne<JobSchedule>().WithMany().HasForeignKey(e => e.ScheduleId).OnDelete(DeleteBehavior.Restrict);
        execution.HasIndex(e => e.RequestId).IsUnique().HasFilter("request_id IS NOT NULL");
        execution.HasIndex(e => new { e.ScheduleId, e.ScheduledAt }).IsUnique().HasFilter("trigger_type = 'Cron'");
        execution.HasIndex(e => e.ScheduleId).IsUnique().HasFilter("status = 'Running'");
        execution.HasIndex(e => new { e.ScheduledAt, e.Id }).HasFilter("status = 'Pending'");
        execution.HasIndex(e => new { e.ScheduleId, e.ScheduledAt, e.Id });
        execution.HasIndex(e => new { e.Status, e.ScheduledAt, e.Id });

        foreach (var type in model.Model.GetEntityTypes())
        foreach (var property in type.GetProperties())
            property.SetColumnName(string.Concat(property.Name.Select((c, i) =>
                char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new InvalidOperationException("Use guarded Scheduling application operations.");
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Use guarded Scheduling application operations.");
}
