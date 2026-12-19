using DERP.Abstractions;

namespace DERP.Web.Pages.Administration.Jobs;

public static class JobNavigation
{
    public const string OverviewPage = "/Administration/Jobs/Index";
    public const string Title = "Job Administration";
    public const string ExecutionsRead = "scheduling.executions.read";

    public sealed record Tab(string Folder, string Label, string Permission)
    {
        public string Page => Folder + "/Index";
    }

    public static IReadOnlyList<Tab> Sections { get; } =
    [
        new("/Administration/Jobs/Definitions", "Job definitions", "scheduling.definitions.read"),
        new("/Administration/Jobs/Schedules", "Scheduled jobs", "scheduling.schedules.read"),
        new("/Administration/Jobs/Executions", "Job executions", ExecutionsRead)
    ];

    public static Tab? SectionFor(string? page) =>
        Sections.SingleOrDefault(tab => page?.StartsWith(tab.Folder + "/", StringComparison.Ordinal) == true);

    public static async Task<IReadOnlyList<Tab>> VisibleSections(IOperationAuthorizer authorizer, CancellationToken ct)
    {
        var visible = new List<Tab>();
        foreach (var tab in Sections)
            if (await authorizer.IsAllowed(tab.Permission, Guid.Empty, ct)) visible.Add(tab);
        return visible;
    }
}

public sealed record JobBreadcrumb(string? Current = null, string? ScheduleName = null, Guid? ScheduleId = null);
public sealed record CreateScheduleAction(string? JobKey = null);
