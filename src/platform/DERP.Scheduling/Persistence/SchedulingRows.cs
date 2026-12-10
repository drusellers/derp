using DERP.Abstractions.Scheduling;

namespace DERP.Scheduling;

public sealed class JobSchedule
{
    public Guid Id { get; set; }
    public string JobKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string CronExpression { get; set; } = "";
    public string TimeZoneId { get; set; } = "UTC";
    public bool IsEnabled { get; set; }
    public Guid? CompanyId { get; set; }
    public string Parameters { get; set; } = "{}";
    public JobMisfirePolicy MisfirePolicy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Revision { get; set; }
    public string CreatedBy { get; set; } = "";
    public string UpdatedBy { get; set; } = "";
}

public sealed class JobExecution
{
    public Guid Id { get; set; }
    public Guid ScheduleId { get; set; }
    public string JobKey { get; set; } = "";
    public string? RuntimeInstanceId { get; set; }
    public JobTriggerType TriggerType { get; set; }
    public string RequestedBy { get; set; } = "";
    public DateTimeOffset ScheduledAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public JobExecutionStatus Status { get; set; }
    public string Parameters { get; set; } = "{}";
    public string? ErrorMessage { get; set; }
    public string? TraceId { get; set; }
    public Guid? CompanyId { get; set; }
    public string TimeZoneId { get; set; } = "UTC";
    public Guid ScheduleRevision { get; set; }
    public Guid? RequestId { get; set; }
    public string? RequestFingerprint { get; set; }
    public Guid? ExecutionToken { get; set; }
    public string? QuartzFireInstanceId { get; set; }
    public string? Result { get; set; }
}
