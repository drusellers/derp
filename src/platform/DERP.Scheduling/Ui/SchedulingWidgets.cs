using DERP.UserInterfaceManagement;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Scheduling;

public interface ISchedulingWorkspaceContext { int Limit { get; } int Offset { get; } Guid? ScheduleId { get; } string? JobKey { get; } }
public sealed class SchedulesWidget(JobOperations jobs) : IWidgetLoader<ISchedulingWorkspaceContext, JobListPage<ScheduleSnapshot>>
{
    public Task<JobListPage<ScheduleSnapshot>> LoadAsync(ISchedulingWorkspaceContext context, CancellationToken ct) =>
        JobListPage<ScheduleSnapshot>.Load((offset, token) => jobs.ListSchedules(context.Limit, offset, context.JobKey, token),
            context.Offset, ct, jobKey: context.JobKey);
}
public sealed class ExecutionsWidget(JobOperations jobs) : IWidgetLoader<ISchedulingWorkspaceContext, JobListPage<ExecutionSnapshot>>
{
    public Task<JobListPage<ExecutionSnapshot>> LoadAsync(ISchedulingWorkspaceContext context, CancellationToken ct) =>
        JobListPage<ExecutionSnapshot>.Load((offset, token) => jobs.ListExecutions(context.Limit, offset, context.ScheduleId, token),
            context.Offset, ct, scheduleId: context.ScheduleId);
}
public static class SchedulingWidgets
{
    public static IServiceCollection AddSchedulingWidgets(this IServiceCollection services)
    {
        services.AddScoped<SchedulesWidget>(); services.AddScoped<ExecutionsWidget>();
        services.AddSingleton(WidgetDefinition.Create<ISchedulingWorkspaceContext,JobListPage<ScheduleSnapshot>,SchedulesWidget>(
            "scheduling.schedules","Scheduled jobs","DERP.Scheduling","/Views/Runtime/_Schedules.cshtml",
            "scheduling.schedules.read",["main"],_ => Guid.Empty,"scheduling",usage:WidgetUsageDefinition.Display));
        services.AddSingleton(WidgetDefinition.Create<ISchedulingWorkspaceContext,JobListPage<ExecutionSnapshot>,ExecutionsWidget>(
            "scheduling.executions","Job executions","DERP.Scheduling","/Views/Runtime/_Executions.cshtml",
            "scheduling.executions.read",["main"],_ => Guid.Empty,"scheduling",usage:WidgetUsageDefinition.Display));
        services.AddSingleton(new UiFeature("scheduling",true)); return services;
    }
}
