using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.UserInterfaceManagement;

public sealed record NavigationLink(NavigationDestination Destination, string Url, string? Current);
public sealed record NavigationGroup(string Name, IReadOnlyList<NavigationLink> Links);
public sealed record EffectiveNavigation(WorkspaceNavigationSnapshot Snapshot, WorkspaceDefinition Selected,
    IReadOnlyList<NavigationLink> All, IReadOnlyList<NavigationLink> Global, IReadOnlyList<NavigationGroup> Groups,
    NavigationLink Settings, NavigationLink Learning, NavigationLink Documentation);

/// <summary>One metadata read and one set of permission checks per request, shared by all shell copies.</summary>
public sealed class WorkspaceNavigationResolver(IWorkspaceNavigationReader store, NavigationRegistry catalog,
    LinkGenerator links, IOperationAuthorizer authorizer, IUiFeatureAvailability features, IHttpContextAccessor http)
{
    private Task<EffectiveNavigation>? resolved;
    public Task<EffectiveNavigation> Resolve() => resolved ??= Load();
    public static WorkspaceDefinition Select(WorkspaceDocument document, string? roleId)
    {
        var active = document.Workspaces.Where(w => w.Active).ToArray();
        var role = ErpRoles.All.FirstOrDefault(r => r.Id == roleId)?.Id ?? "sales";
        return active.FirstOrDefault(w => w.RoleIds?.Contains(role) == true)
            ?? active.FirstOrDefault(w => w.Id == WorkspaceNavigationRegistry.StarterForRole(role)) ?? active[0];
    }
    public static (int Score, string? Current) Match(NavigationDestination destination, HttpContext context)
    {
        var page = context.Request.RouteValues["page"]?.ToString() ?? "";
        if (destination.Target is PageTarget target && page.Equals(target.Page, StringComparison.OrdinalIgnoreCase)
            && target.RouteValues.All(value => string.Equals(context.Request.RouteValues[value.Key]?.ToString(), value.Value, StringComparison.Ordinal)))
            return (10000 + page.Length + target.RouteValues.Count, destination.Id == "erd" && context.Request.RouteValues["assemblyName"] is not null ? "location" : "page");
        if (destination.PageSection is { } section && page.StartsWith(section, StringComparison.OrdinalIgnoreCase)) return (section.Length, "location");
        var controller = context.Request.RouteValues["controller"]?.ToString();
        var action = context.Request.RouteValues["action"]?.ToString();
        if (destination.RecordController is { } record && (record == controller || record == controller + ":" + action)) return (500, "location");
        if (destination.Target is NamedRouteTarget named && context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IRouteNameMetadata>()?.RouteName == named.Name)
            return (10000, "page");
        // Generic layout editor identifies its owning record screen explicitly.
        if (destination.Id == "workspaces" && page == "/Settings/WorkspaceDetail") return (500, "location");
        if (page == "/ScreenLayouts/Edit" && destination.ScreenKey is { } screen && context.Request.RouteValues["screenKey"]?.ToString() == screen)
            return (500, "location");
        return (0, null);
    }
    private async Task<EffectiveNavigation> Load()
    {
        var context = http.HttpContext ?? throw new InvalidOperationException("Navigation requires an HTTP request.");
        var snapshot = await store.Effective(context.RequestAborted);
        if (snapshot.Diagnostic is not null) Serilog.Log.Warning("Workspace navigation fallback at revision {Revision}", snapshot.Version);
        var selected = Select(snapshot.Document, DERP.Web.Processes.WorkspaceRole.Resolve(context.Request).Id);
        var available = new List<NavigationLink>();
        foreach (var destination in catalog.All)
        {
            if (destination.Feature is { } feature && !features.IsEnabled(feature)) continue;
            if (destination.Permission is { } permission && !await authorizer.IsAllowed(permission,
                permission == "ReadWorkspaceNavigation" ? Guid.Parse(WorkspaceNavigation.SingletonId) : Guid.Empty, context.RequestAborted)) continue;
            var url = NavigationUrls.Generate(links, destination, context.Request.PathBase);
            if (url is null) throw new InvalidOperationException($"Navigation target '{destination.Id}' cannot be generated.");
            available.Add(new(destination, url, null));
        }
        var match = available.Select(l => (Link: l, Match: Match(l.Destination, context))).Where(x => x.Match.Score > 0)
            .OrderByDescending(x => x.Match.Score).ThenBy(x => x.Link.Destination.Id, StringComparer.Ordinal).FirstOrDefault();
        var all = Array.AsReadOnly(available.Select(l => l.Destination.Id == match.Link?.Destination.Id ? l with { Current = match.Match.Current } : l).ToArray());
        var byId = all.ToDictionary(l => l.Destination.Id, StringComparer.Ordinal);
        var groups = Array.AsReadOnly(selected.Groups.Select(g => new NavigationGroup(g.Name, Array.AsReadOnly(g.Destinations
            .Where(id => id is not ("overview" or "open-work" or "all-pages" or "settings" or "documentation" or "processes" or "learning-home" or "learning" or "glossary" or "decision-graphs") && byId.ContainsKey(id)).Select(id => byId[id]).ToArray()))).ToArray());
        var settings = byId["settings"];
        if (settings.Current is null && match.Link?.Destination.Category == "Configuration" && !groups.SelectMany(g => g.Links).Any(l => l.Current is not null))
            settings = settings with { Current = "location" };
        var learning = byId["learning-home"];
        if (learning.Current is null && match.Link?.Destination.Category == "Learning"
            && match.Link.Destination.Id != "processes" && !groups.SelectMany(g => g.Links).Any(l => l.Current is not null))
            learning = learning with { Current = "location" };
        var documentation = byId["documentation"];
        if (documentation.Current is null && match.Link?.Destination.Category == "Documentation" && !groups.SelectMany(g => g.Links).Any(l => l.Current is not null))
            documentation = documentation with { Current = "location" };
        return new(snapshot, selected, all,
            Array.AsReadOnly(new[] { "overview", "open-work", "all-pages", "processes" }.Where(byId.ContainsKey).Select(id => byId[id]).ToArray()),
            groups, settings, learning, documentation);
    }
}
public static class NavigationUrls
{
    public static string? Generate(LinkGenerator links, NavigationDestination destination, PathString pathBase = default) => destination.Target switch
    {
        PageTarget page => links.GetPathByPage(page.Page, handler: null, values: PageValues(page), pathBase: pathBase),
        NamedRouteTarget route => links.GetPathByName(route.Name, values: new { }, pathBase: pathBase),
        _ => null
    };

    private static RouteValueDictionary PageValues(PageTarget page)
    {
        var values = new RouteValueDictionary { ["assemblyName"] = "" };
        foreach (var (key, value) in page.RouteValues) values[key] = value;
        return values;
    }
}

internal sealed class NavigationTargetValidation(NavigationRegistry catalog, LinkGenerator links) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken ct) => Task.CompletedTask;
    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken ct)
    {
        foreach (var destination in catalog.All)
            if (NavigationUrls.Generate(links, destination) is null)
                throw new InvalidOperationException($"Navigation target '{destination.Id}' is not a registered context-free route.");
        return Task.CompletedTask;
    }
    public Task StoppingAsync(CancellationToken ct) => Task.CompletedTask;
    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken ct) => Task.CompletedTask;
}

public static class WorkspaceNavigationServices
{
    public static IServiceCollection AddWorkspaceNavigation(this IServiceCollection services)
    {
        services.AddSingleton<NavigationRegistry>();
        services.AddHostedService<NavigationTargetValidation>();
        services.AddSingleton<IWorkspaceNavigationRegistry, WorkspaceNavigationRegistry>();
        services.AddScoped<WorkspaceNavigationStore>();
        services.AddScoped<IWorkspaceNavigationReader>(s => s.GetRequiredService<WorkspaceNavigationStore>());
        services.AddScoped<WorkspaceNavigationResolver>();
        return services;
    }
}
