using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using DERP.Abstractions.Runtime;
using DERP.Abstractions.Scheduling;
using DERP.Scheduling;
using Quartz;

namespace DERP.Host.Runtime.Scheduling;

/// <summary>One identity per schedule for cron AND manual triggers. No module sees Quartz contracts.</summary>
[DisallowConcurrentExecution]
public sealed class QuartzScheduledJob(IServiceScopeFactory scopes, JobRegistry registry, JobExecutionScopes executionScopes,
    IRuntimeContext runtime, IHostApplicationLifetime lifetime) : IJob
{
    public static readonly ActivitySource Activities = new("DERP.Scheduling");
    public static readonly Meter Metrics = new("DERP.Scheduling");
    private static readonly Counter<long> Executions = Metrics.CreateCounter<long>("derp.scheduling.executions");
    private static readonly Histogram<double> Duration = Metrics.CreateHistogram<double>("derp.scheduling.duration", "s");

    public async Task Execute(IJobExecutionContext quartz)
    {
        if (!Guid.TryParse(quartz.JobDetail.Key.Name, out var scheduleId) || quartz.JobDetail.Key.Group != ScheduleReconciler.Group)
            throw new InvalidOperationException("Quartz job is not owned by DERP.");
        using var origin = OperationExecution.BeginOrigin(OperationInterface.ScheduledJob, OperationHost.Server);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(quartz.CancellationToken, lifetime.ApplicationStopping);
        await using var administration = scopes.CreateAsyncScope();
        var store = administration.ServiceProvider.GetRequiredService<SchedulingExecutionStore>();
        if (quartz.Recovering)
        {
            // Cluster recovery records ambiguity, never replays arbitrary business effects.
            await store.Interrupt(scheduleId, cancelled.Token);
            return;
        }
        JobExecution? execution;
        if (quartz.MergedJobDataMap.TryGetValue("executionId", out var manualValue) && Guid.TryParse(manualValue as string, out var manualId))
            execution = await store.Execution(manualId, cancelled.Token);
        else if (quartz.MergedJobDataMap.TryGetValue("revision", out var revisionValue) && Guid.TryParse(revisionValue as string, out var revision))
            execution = await store.AdmitCron(scheduleId, revision,
                quartz.ScheduledFireTimeUtc ?? quartz.FireTimeUtc, cancelled.Token);
        else throw new InvalidOperationException("DERP trigger metadata is incomplete.");
        if (execution is null || execution.ScheduleId != scheduleId || execution.Status != JobExecutionStatus.Pending) return;
        using var activity = Activities.StartActivity("scheduled-job", ActivityKind.Internal)
            ?? new Activity("scheduled-job").Start();
        OperationExecution.Current.ApplyTags(activity);
        activity.SetTag("derp.execution.id", execution.Id).SetTag("derp.schedule.id", scheduleId)
            .SetTag("derp.job.key", execution.JobKey).SetTag("derp.runtime.instance", runtime.InstanceId);
        using var parameters = JsonDocument.Parse(execution.Parameters);
        var context = new JobExecutionContext
        {
            ExecutionId = execution.Id, ScheduleId = new(scheduleId), JobKey = execution.JobKey,
            RequestedBy = execution.RequestedBy, TriggerType = execution.TriggerType,
            RuntimeInstanceId = runtime.InstanceId, ScheduledAt = execution.ScheduledAt,
            TimeZoneId = execution.TimeZoneId, CompanyId = execution.CompanyId, Parameters = parameters.RootElement.Clone()
        };
        var token = Guid.NewGuid();
        var claimed = false;
        var status = JobExecutionStatus.Failed;
        string? category = null;
        var stopwatch = Stopwatch.StartNew();
        using var stopOwnership = new CancellationTokenSource();
        Task? ownership = null;
        try
        {
            await using var executionScope = await executionScopes.Open(context, cancelled.Token);
            if (execution.TriggerType == JobTriggerType.Manual && !registry.Get(execution.JobKey).Definition.AllowManualExecution)
                throw new UnauthorizedAccessException("Manual execution is disabled.");
            claimed = await store.Claim(execution.Id, token, runtime.InstanceId, quartz.FireInstanceId,
                activity.TraceId.ToString(), cancelled.Token);
            if (!claimed) return;
            ownership = ObserveOwnership(execution.Id, token, stopOwnership.Token, cancelled);
            Serilog.Log.Information("Scheduled execution {ExecutionId} of {JobKey} started on {RuntimeInstanceId} with trace {TraceId}.",
                execution.Id, execution.JobKey, runtime.InstanceId, activity.TraceId);
            var job = (IScheduledJob)executionScope.ServiceProvider.GetRequiredService(registry.Get(execution.JobKey).JobType);
            await job.ExecuteAsync(context, cancelled.Token);
            cancelled.Token.ThrowIfCancellationRequested();
            status = JobExecutionStatus.Succeeded;
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
        { status = JobExecutionStatus.Cancelled; category = "execution-cancelled; verify business effects before resubmission"; }
        catch (Exception error)
        {
            status = JobExecutionStatus.Failed;
            category = error switch
            {
                UnauthorizedAccessException => "authorization-denied",
                ArgumentException => "invalid-job-parameters-or-company",
                KeyNotFoundException => "job-definition-unavailable",
                InvalidOperationException => "job-unavailable-or-invalid-state",
                _ => "job-failed"
            };
            activity.SetStatus(ActivityStatusCode.Error, category);
        }
        finally
        {
            await stopOwnership.CancelAsync();
            if (ownership is not null) await ownership;
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                if (claimed)
                {
                    var recorded = await store.Complete(execution.Id, token, status, category, context.Result?.GetRawText(), cleanup.Token);
                    if (recorded != 1)
                        Serilog.Log.Warning("Execution {ExecutionId} lost outcome ownership; no terminal update was made.", execution.Id);
                    Executions.Add(1, new KeyValuePair<string, object?>("status", status.ToString()));
                    Duration.Record(stopwatch.Elapsed.TotalSeconds);
                    Serilog.Log.Information("Scheduled execution {ExecutionId} ended with {Status}.", execution.Id, status);
                }
                else if (category is not null) await store.RejectPending(execution.Id, category, cleanup.Token);
            }
            catch (Exception error)
            {
                Serilog.Log.Error("Execution {ExecutionId} outcome could not be recorded ({Category}); retain ambiguity for recovery.",
                    execution.Id, error.GetType().Name);
            }
        }
    }

    private async Task ObserveOwnership(Guid execution, Guid token, CancellationToken stop, CancellationTokenSource cancelled)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stop);
                await using var scope = scopes.CreateAsyncScope();
                if (!await scope.ServiceProvider.GetRequiredService<SchedulingExecutionStore>().Owns(execution, token, stop))
                { await cancelled.CancelAsync(); return; }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception) { await cancelled.CancelAsync(); } // Uncertain ownership must stop cooperative business work.
    }
}
