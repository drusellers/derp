using System.Text.Json;
using DERP.Abstractions.Scheduling;

namespace DERP.Scheduling;

public sealed record DiagnosticParameters(int DelaySeconds = 0);

public sealed class DiagnosticJob : IScheduledJob
{
    public static IReadOnlyList<ScheduledJobContribution> Contributions { get; } = ScheduledJobs.Define(jobs =>
        jobs.Register<DiagnosticJob>(new()
        {
            Key = "scheduling.diagnostic", Module = "scheduling", Name = "Runtime diagnostic",
            Description = "Record a bounded execution and runtime identity summary without business changes.",
            DefaultCron = "0 0/15 * * * ?", AllowManualExecution = true, AllowsGlobalExecution = true,
            ParameterType = typeof(DiagnosticParameters), ValidateParameters = parameters => Validate(JobParameters.Read<DiagnosticParameters>(parameters))
        }));

    private static void Validate(DiagnosticParameters parameters)
    { if (parameters.DelaySeconds is < 0 or > 30) throw new ArgumentException("Diagnostic delay must be 0–30 seconds."); }

    public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        var parameters = JobParameters.Read<DiagnosticParameters>(context.Parameters);
        Validate(parameters);
        await Task.Delay(TimeSpan.FromSeconds(parameters.DelaySeconds), cancellationToken);
        context.RecordResult(JsonSerializer.SerializeToElement(new
        {
            executionId = context.ExecutionId, runtimeInstanceId = context.RuntimeInstanceId,
            scheduledAt = context.ScheduledAt, triggerType = context.TriggerType.ToString()
        }));
    }
}
