using System.Text.Json;
using DERP.EdiIntegration;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Edi;

public interface IEdiWorkspaceContext { }
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class EdiWorkspaceArguments;
public sealed class EdiWorkspaceContextAdapter : IScreenContextAdapter, IEdiWorkspaceContext
{
    public string Key => "edi-workspace";
    public Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct)
    { ct.ThrowIfCancellationRequested(); return Task.FromResult(new ResolvedScreenContext(this, Guid.Empty)); }
}
public sealed class EdiMetricsWidget(EdiWorkspaceOperations operations, RequestDataLoader reads) : IWidgetLoader<IEdiWorkspaceContext, EdiWorkspaceMetrics>
{
    private sealed record ReadKey;
    public Task<EdiWorkspaceMetrics> LoadAsync(IEdiWorkspaceContext context, CancellationToken ct) =>
        reads.GetAsync("edi.workspace-metrics", new ReadKey(), "ReadEdiDashboard", Guid.Empty, operations.Metrics, ct);
}
public sealed record EdiRecentModel(IReadOnlyList<EdiRecentActivity> Rows);
public sealed class EdiRecentWidget(EdiWorkspaceOperations operations) : IWidgetLoader<IEdiWorkspaceContext, EdiRecentModel>
{ public async Task<EdiRecentModel> LoadAsync(IEdiWorkspaceContext context, CancellationToken ct) => new(await operations.Recent(ct)); }

public static class EdiScreens
{
    public const string Workspace = "edi.management.workspace";
    public const string Attention = "edi.management.attention";
}
public static class EdiUiRegistration
{
    private static WidgetDefinition Metric(string key, string title, string partial, params string[] regions) =>
        WidgetDefinition.Create<IEdiWorkspaceContext, EdiWorkspaceMetrics, EdiMetricsWidget>("edi." + key, title, "DERP.EdiIntegration",
            "/Views/Edi/Widgets/_" + partial + ".cshtml", "ReadEdiDashboard", regions, _ => Guid.Empty,
            "edi-operations", usage: WidgetUsageDefinition.Display);

    private static readonly (string Region, WidgetDefinition Widget)[] Layout =
    [
        ("summary", Metric("attention", "Transactions requiring attention", "Attention", "summary", "main", "aside")),
        ("summary", Metric("unprocessed", "Unprocessed transactions", "Unprocessed", "summary", "main", "aside")),
        ("summary", Metric("processed", "Successfully processed transactions", "Processed", "summary", "main", "aside")),
        ("summary", Metric("failed", "Failed transactions", "Failed", "summary", "main", "aside")),
        ("summary", Metric("documents-today", "Documents received today (UTC)", "DocumentsToday", "summary", "main", "aside")),
        ("exceptions", Metric("unresolved-items", "Unresolved item exceptions", "UnresolvedItems", "summary", "main", "aside", "exceptions")),
        ("exceptions", Metric("unresolved-locations", "Unresolved location exceptions", "UnresolvedLocations", "summary", "main", "aside", "exceptions")),
        ("main", WidgetDefinition.Create<IEdiWorkspaceContext, EdiRecentModel, EdiRecentWidget>("edi.recent", "Recent processing activity", "DERP.EdiIntegration",
            "/Views/Edi/Widgets/_Recent.cshtml", "ReadEdiRecentActivity", ["main", "aside"], _ => Guid.Empty,
            "edi-operations", usage: WidgetUsageDefinition.Display)),
        ("aside", Metric("volume", "Transaction volume by type", "Volume", "summary", "main", "aside"))
    ];
    public static IReadOnlyList<WidgetDefinition> Widgets { get; } = Array.AsReadOnly(Layout.Select(x => x.Widget).ToArray());
    public static IReadOnlyList<DefaultWidgetPlacement> Placements { get; } = Layout.Select((x, index) =>
        new DefaultWidgetPlacement(EdiScreens.Workspace, x.Region, x.Widget.Key, index)).ToArray();

    public static IServiceCollection AddEdiWidgets(this IServiceCollection services)
    {
        services.AddScoped<EdiMetricsWidget>(); services.AddScoped<EdiRecentWidget>();
        services.AddSingleton(new UiFeature("edi-operations", true));
        services.AddSingleton(new ScreenDefinition(EdiScreens.Workspace, ["summary", "exceptions", "main", "aside"]));
        foreach (var definition in Widgets) services.AddSingleton(definition);
        foreach (var placement in Placements) services.AddSingleton(placement);
        services.AddSingleton(new ScreenAddressDefinition(EdiScreens.Workspace, "page:/Pages/Edi/Index.cshtml", "EDI Management", "DERP.EdiIntegration",
            "Actual committed EDI activity and explicit exception-resolution operations; no automatic sales approval.", new PageTarget("/Edi/Index"), "edi-workspace", [], "ReadEdiDashboard", "edi-operations"));
        services.AddSingleton(new ScreenAddressDefinition(EdiScreens.Attention, "page:/Pages/Edi/Attention.cshtml", "EDI transactions requiring attention", "DERP.EdiIntegration",
            "Retained blocking diagnostics and links to their authorized transaction resolution screens.", new PageTarget("/Edi/Attention"), "edi-workspace", [], "ReadEdiAttentionQueue", "edi-operations"));
        services.AddSingleton(new ScreenContextDefinition("edi-workspace", typeof(EdiWorkspaceArguments), [new("edi-workspace", typeof(IEdiWorkspaceContext))]));
        services.AddScoped<IScreenContextAdapter, EdiWorkspaceContextAdapter>();
        return services;
    }
}
