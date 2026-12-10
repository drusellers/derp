using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

public sealed class SchedulingModule : IModule
{
    public ModuleDefinition Definition { get; } = new("scheduling", "DERP.Scheduling", "Scheduling",
        "Code-owned job definitions, durable administrator schedules and retained execution evidence.", "platform")
    {
        Dependencies = ["DERP.Abstractions", "DERP.Data", "DERP.ModuleManagement", "DERP.UserInterfaceManagement"],
        PublicSurfaceReviewed = true,
        CliRoots = ["jobs"],
        Operations = DERP.Scheduling.SchedulingPublicSurface.All,
        ScheduledJobs = DERP.Scheduling.DiagnosticJob.Contributions,
        Permissions =
        [
            new("scheduling.definitions.read", "Inspect code-owned scheduled job definitions."),
            new("scheduling.schedules.read", "Inspect schedules and administrative intent."),
            new("scheduling.schedules.manage", "Create and revise administrator-owned schedules."),
            new("scheduling.schedules.run", "Submit a durable manual execution request."),
            new("scheduling.executions.read", "Inspect retained execution evidence and safe summaries."),
            new("scheduling.workers.run", "Allow the explicit scheduler system principal to execute jobs.")
        ]
    };
}
