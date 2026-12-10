using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.Abstractions.Scheduling;

public readonly record struct JobScheduleId(Guid Value);
public enum JobMisfirePolicy { Skip, FireOnce }
public enum JobExecutionStatus { Pending, Running, Succeeded, Failed, Cancelled, Interrupted }
public enum JobTriggerType { Cron, Manual }
public enum JobRecoveryPolicy { MarkInterrupted }

public interface IScheduledJob
{
    Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken);
}

public interface IJobRegistry
{
    void Register<TJob>(JobDefinition definition) where TJob : class, IScheduledJob;
}

/// <summary>Durable administrative intent only. Implementations must never execute a job inline.</summary>
public interface IJobScheduler
{
    Task TriggerAsync(JobScheduleId scheduleId, CancellationToken cancellationToken);
    Task PauseAsync(JobScheduleId scheduleId, CancellationToken cancellationToken);
    Task ResumeAsync(JobScheduleId scheduleId, CancellationToken cancellationToken);
}

public sealed record JobDefinition
{
    public required string Key { get; init; }
    public required string Module { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public string? DefaultCron { get; init; }
    public bool AllowManualExecution { get; init; }
    public bool AllowsGlobalExecution { get; init; }
    public JobRecoveryPolicy RecoveryPolicy { get; init; } = JobRecoveryPolicy.MarkInterrupted;
    public IReadOnlyList<string> RequiredOperations { get; init; } = [];
    public IReadOnlyList<string> RequiredFeatures { get; init; } = [];
    [JsonIgnore] public Type ParameterType { get; init; } = typeof(EmptyJobParameters);
    [JsonIgnore] public Action<JsonElement> ValidateParameters { get; init; } =
        parameters => JobParameters.Read<EmptyJobParameters>(parameters);
}

public sealed record EmptyJobParameters;

public sealed record ScheduledJobContribution(JobDefinition Definition, [property: JsonIgnore] Type JobType);

/// <summary>Typed owner contribution builder. Persisted values cannot select executable types.</summary>
public static class ScheduledJobs
{
    public static IReadOnlyList<ScheduledJobContribution> Define(Action<IJobRegistry> register)
    {
        var builder = new ContributionBuilder();
        register(builder);
        return Array.AsReadOnly(builder.Jobs.ToArray());
    }

    private sealed class ContributionBuilder : IJobRegistry
    {
        public List<ScheduledJobContribution> Jobs { get; } = [];
        public void Register<TJob>(JobDefinition definition) where TJob : class, IScheduledJob =>
            Jobs.Add(new(definition, typeof(TJob)));
    }
}

public sealed class JobExecutionContext
{
    public required Guid ExecutionId { get; init; }
    public required JobScheduleId ScheduleId { get; init; }
    public required string JobKey { get; init; }
    public required string RuntimeInstanceId { get; init; }
    public required string RequestedBy { get; init; }
    public required JobTriggerType TriggerType { get; init; }
    public required DateTimeOffset ScheduledAt { get; init; }
    public required string TimeZoneId { get; init; }
    /// <summary>Null explicitly means global, never inherited request/company state.</summary>
    public required Guid? CompanyId { get; init; }
    public required JsonElement Parameters { get; init; }
    public JsonElement? Result { get; private set; }

    /// <summary>Safe bounded advisory/technical summary, not arbitrary business data or secrets.</summary>
    public void RecordResult(JsonElement summary)
    {
        JobParameters.RequireObject(summary, 4096);
        Result = summary.Clone();
    }
}

public static class JobParameters
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 16
    };

    static JobParameters() => Json.MakeReadOnly(populateMissingResolver: true);

    public static void RequireObject(JsonElement value, int maximumBytes = 16384)
    {
        if (value.ValueKind != JsonValueKind.Object ||
            System.Text.Encoding.UTF8.GetByteCount(value.GetRawText()) > maximumBytes)
            throw new ArgumentException("Job parameters/results must be bounded JSON objects.");
        if (value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != value.EnumerateObject().Count())
            throw new ArgumentException("Duplicate JSON properties are not allowed.");
    }

    public static T Read<T>(JsonElement parameters)
    {
        RequireObject(parameters);
        try { return parameters.Deserialize<T>(Json) ?? throw new ArgumentException("Job parameters are required."); }
        catch (JsonException) { throw new ArgumentException("Parameters do not match the job contract."); }
    }
}

/// <summary>Infrastructure association check; no implied multi-tenant authority.</summary>
public interface IJobCompanyBinding
{
    Task RequireCompatible(Guid? companyId, CancellationToken cancellationToken);
}
