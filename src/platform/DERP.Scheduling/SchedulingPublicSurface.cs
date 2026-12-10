using DERP.Abstractions.Modules;

namespace DERP.Scheduling;

internal static class SchedulingPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> All { get; } =
    [
        Op(typeof(JobCatalog), nameof(JobCatalog.List), "scheduling.definitions.list", false, "scheduling.definitions.read"),
        Op(typeof(JobCatalog), nameof(JobCatalog.Describe), "scheduling.definitions.describe", false, "scheduling.definitions.read"),
        Op(typeof(JobOperations), nameof(JobOperations.ListSchedules), "scheduling.schedules.list", false, "scheduling.schedules.read"),
        Op(typeof(JobOperations), nameof(JobOperations.GetSchedule), "scheduling.schedules.describe", false, "scheduling.schedules.read"),
        Op(typeof(JobOperations), nameof(JobOperations.Save), "scheduling.schedules.save", true, "scheduling.schedules.manage"),
        Op(typeof(JobOperations), nameof(JobOperations.Pause), "scheduling.schedules.pause", true, "scheduling.schedules.manage"),
        Op(typeof(JobOperations), nameof(JobOperations.Resume), "scheduling.schedules.resume", true, "scheduling.schedules.manage"),
        Op(typeof(JobOperations), nameof(JobOperations.Run), "scheduling.schedules.run", true, "scheduling.schedules.run"),
        Op(typeof(JobOperations), nameof(JobOperations.ListExecutions), "scheduling.executions.list", false, "scheduling.executions.read"),
        Op(typeof(JobOperations), nameof(JobOperations.GetExecution), "scheduling.executions.describe", false, "scheduling.executions.read")
    ];
    private static ModuleOperationDefinition Op(Type service, string method, string id, bool writes, string permission) =>
        ModuleOperation.ForMethod(service, id, method, "Authorized scheduling administration; registration never grants job execution.",
            writes ? ModuleOperationKind.Command : ModuleOperationKind.Query, method,
            service.GetMethod(method)!.GetParameters().Select(p => p.ParameterType).ToArray(), [permission]);
}
