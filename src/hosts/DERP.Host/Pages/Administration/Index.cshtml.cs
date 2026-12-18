using DERP.Abstractions;
using DERP.DatabaseAdministration;
using DERP.EventManagement;
using DERP.RuntimeManagement;
using DERP.Scheduling;
using DERP.Web.Widgets.DatabaseAdministration;
using DERP.Web.Widgets.Events;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;

namespace DERP.Web.Pages.Administration;

public sealed class IndexModel(IOperationAuthorizer authorizer, IDatabaseDiagnostics database, EventQueries events,
    JobOperations jobs, RuntimeQueries runtime) : PageModel
{
    public sealed record Destination(string Page, string Label);
    public sealed record Metric(string Label, string Value);
    public sealed record Summary(IReadOnlyList<Metric> Metrics, string? Note = null);
    public sealed record Area(string Title, string Description, IReadOnlyList<Destination> Destinations, Summary? Snapshot = null);

    public IReadOnlyList<Area> Areas { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var areas = new List<Area>();
        var databaseLinks = await Links(ct,
            (DatabasePermissions.Health, "/Administration/Database/Index", "Database overview"),
            (DatabasePermissions.Activity, "/Administration/Database/Activity", "Sessions and transactions"),
            (DatabasePermissions.Queries, "/Administration/Database/Queries", "Query performance"),
            (DatabasePermissions.Catalog, "/Administration/Database/Storage", "Storage"));
        var hasHealth = databaseLinks.Any(link => link.Page == "/Administration/Database/Index");
        if (!hasHealth) databaseLinks.Add(new("/Administration/Database/Setup", "Database setup guide"));
        var databaseSummary = hasHealth ? await Read(async token =>
        {
            var status = await database.Status(token);
            return new([new("Connection", "Connected"), new("Database size", DatabasePresentation.Bytes(status.Server.SizeBytes))],
                "Sampled " + DatabasePresentation.Time(status.Sample.CollectedAt));
        }, ct) : null;
        areas.Add(new("Database Administration", "Inspect PostgreSQL health, activity, query performance, and storage.", databaseLinks, databaseSummary));

        var overview = EventScreens.Get(EventScreens.Workspace);
        var catalog = EventScreens.Get(EventScreens.Catalog);
        var deliveries = EventScreens.Get(EventScreens.Deliveries);
        var eventLinks = await Links(ct, (overview.Permission, overview.Page, "Events overview"),
            (catalog.Permission, catalog.Page, "Event catalog"), (deliveries.Permission, deliveries.Page, "Event deliveries"));
        if (eventLinks.Count > 0)
        {
            var eventSummary = eventLinks.Any(link => link.Page == overview.Page) ? await Read(async token =>
            {
                var end = DateTimeOffset.UtcNow;
                var metrics = await events.GetMetrics(new(From: end.AddDays(-1), To: end), bucketHours: 24, ct: token);
                return new([new("Published events", metrics.Published.ToString("N0")), new("Dead-lettered deliveries", metrics.DeadLetters.ToString("N0"))],
                    "For visible events published in the last 24 hours.");
            }, ct) : null;
            areas.Add(new("Event Management", "Follow published events, subscriptions, and delivery outcomes.", eventLinks, eventSummary));
        }

        var schedulerLinks = await Links(ct,
            ("scheduling.schedules.read", "/Administration/Runtime/Jobs/Schedules/Index", "Scheduled jobs"),
            ("scheduling.definitions.read", "/Administration/Runtime/Jobs/Definitions/Index", "Job definitions"),
            ("scheduling.executions.read", "/Administration/Runtime/Jobs/Executions/Index", "Job executions"));
        if (schedulerLinks.Count > 0)
        {
            var schedulerSummary = schedulerLinks.Any(link => link.Page == "/Administration/Runtime/Jobs/Executions/Index")
                ? await Read(async token =>
                {
                    var recent = await jobs.ListExecutions(limit: 10, ct: token);
                    return recent.Rows.FirstOrDefault() is { } row
                        ? new([new("Latest visible execution", row.Status.ToString())], "Scheduled " + DatabasePresentation.Time(row.ScheduledAt))
                        : new([], "No visible executions in the recent results.");
                }, ct)
                : null;
            areas.Add(new("Scheduler", "Browse job definitions, schedules, and recorded executions.", schedulerLinks, schedulerSummary));
        }
        var runtimeLinks = await Links(ct,
            ("runtime.instances.read", "/Administration/Runtime/Index", "Runtime instances"),
            ("runtime.instances.read", "/Administration/Runtime/Diagnostics", "Runtime diagnostics"));
        if (runtimeLinks.Count > 0)
        {
            var runtimeSummary = await Read(async token =>
            {
                var instances = await runtime.List(limit: 1, ct: token);
                return instances.Rows.FirstOrDefault() is { } latest
                    ? new([new("Latest instance heartbeat", latest.Available ? "Current" : "Stale"),
                           new("Roles on that instance", string.Join(", ", latest.ActiveRoles))],
                        "Last seen " + DatabasePresentation.Time(latest.LastHeartbeatAt) + ". A heartbeat records process presence, not readiness.")
                    : new([], "No runtime instance heartbeats have been recorded.");
            }, ct);
            areas.Add(new("Runtime", "Inspect host instances, active roles, and heartbeat availability.", runtimeLinks, runtimeSummary));
        }
        Areas = areas;
    }

    private async Task<List<Destination>> Links(CancellationToken ct, params (string Permission, string Page, string Label)[] candidates)
    {
        var links = new List<Destination>();
        foreach (var (permission, page, label) in candidates)
            if (await authorizer.IsAllowed(permission, Guid.Empty, ct)) links.Add(new(page, label));
        return links;
    }

    private static async Task<Summary> Read(Func<CancellationToken, Task<Summary>> load, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(3));
        try { return await load(budget.Token); }
        catch (DatabaseUnavailableException error) { return new([], DatabasePresentation.Unavailable(error.Code)); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new([], "Summary timed out."); }
        catch (Exception error) when (error is DatabaseReadException or UnauthorizedAccessException or NpgsqlException or TimeoutException ||
            error is InvalidOperationException { InnerException: NpgsqlException or TimeoutException })
        { return new([], "Summary unavailable."); }
    }
}
