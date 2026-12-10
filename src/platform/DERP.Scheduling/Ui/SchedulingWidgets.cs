using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Scheduling;

public interface ISchedulingWorkspaceContext { int Limit { get; } int Offset { get; } Guid? ScheduleId { get; } string? JobKey { get; } }
public sealed class SchedulesWidget(JobOperations jobs) : IWidgetLoader<ISchedulingWorkspaceContext, JobPage<ScheduleSnapshot>>
{
    public Task<JobPage<ScheduleSnapshot>> LoadAsync(ISchedulingWorkspaceContext context, CancellationToken ct) =>
        jobs.ListSchedules(context.Limit,context.Offset,context.JobKey,ct);
}
public sealed class ExecutionsWidget(JobOperations jobs) : IWidgetLoader<ISchedulingWorkspaceContext, JobPage<ExecutionSnapshot>>
{
    public Task<JobPage<ExecutionSnapshot>> LoadAsync(ISchedulingWorkspaceContext context, CancellationToken ct) =>
        jobs.ListExecutions(context.Limit,context.Offset,context.ScheduleId,ct);
}
public static class SchedulingWidgets
{
    public static IServiceCollection AddSchedulingWidgets(this IServiceCollection services)
    {
        services.AddScoped<SchedulesWidget>(); services.AddScoped<ExecutionsWidget>();
        services.AddSingleton(WidgetDefinition.Create<ISchedulingWorkspaceContext,JobPage<ScheduleSnapshot>,SchedulesWidget>(
            "scheduling.schedules","Scheduled jobs","DERP.Scheduling","/Views/Runtime/_Schedules.cshtml",
            "scheduling.schedules.read",["main"],_ => Guid.Empty,"scheduling",usage:WidgetUsageDefinition.Display));
        services.AddSingleton(WidgetDefinition.Create<ISchedulingWorkspaceContext,JobPage<ExecutionSnapshot>,ExecutionsWidget>(
            "scheduling.executions","Job executions","DERP.Scheduling","/Views/Runtime/_Executions.cshtml",
            "scheduling.executions.read",["main"],_ => Guid.Empty,"scheduling",usage:WidgetUsageDefinition.Display));
        services.AddSingleton(new UiFeature("scheduling",true)); return services;
    }
}
