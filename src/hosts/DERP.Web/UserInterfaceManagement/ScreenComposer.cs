using System.Collections.ObjectModel;
using System.Diagnostics;
using DERP.Abstractions;

namespace DERP.Web.UserInterfaceManagement;

/// <summary>Loads only applicable, enabled, authorized widgets before Razor. EF work is sequential.</summary>
public sealed class ScreenComposer(WidgetRegistry registry, IOperationAuthorizer authorizer, IServiceProvider services,
    IUiFeatureAvailability? features = null, ScreenLayoutResolver? layouts = null)
{
    public async Task<ComposedScreen> ComposeAsync(string screenKey, object context, CancellationToken ct, ScreenTabDefinition? tab = null)
    {
        using var composition = UiDiagnostics.Start("screen.compose", screenKey);
        try
        {
            ResolvedScreenLayout selected;
            using (var layout = UiDiagnostics.Start("layout.resolve", screenKey))
            {
                selected = tab is { UsesRoleLayout: false }
                    ? new("code.tab." + tab.Key, false, false, null, Array.AsReadOnly(tab.Placements.Select(p =>
                        new DERP.UserInterfaceManagement.PlacementWrite(Guid.Empty, p.WidgetKey, p.RegionKey, p.SortOrder,
                            ConfigurationVersion: registry.Get(p.WidgetKey).ConfigurationVersion)).ToArray()),
                        services.GetService<IHttpContextAccessor>()?.HttpContext is { } http ? DERP.Web.Processes.WorkspaceRole.Resolve(http.Request).Id : null, Source: "tab")
                    : layouts is null ? ScreenLayoutResolver.CodeDefault(screenKey, registry) : await layouts.Resolve(screenKey, ct);
                layout?.SetTag("tab.key", tab?.Key);
                layout?.SetTag("layout.key", selected.Key).SetTag("layout.cache_hit", selected.CacheHit)
                    .SetTag("layout.version", selected.Version?.ToString()).SetTag("workspace.role", selected.WorkspaceRole).SetTag("layout.source", selected.Source);
            }
            for (var parent = composition; parent is not null; parent = parent.Parent)
                parent.SetTag("layout.key", selected.Key).SetTag("layout.cache_hit", selected.CacheHit).SetTag("layout.version", selected.Version?.ToString())
                    .SetTag("workspace.role", selected.WorkspaceRole).SetTag("layout.source", selected.Source).SetTag("tab.key", tab?.Key);
            var placements = selected.Placements;
            var regions = new Dictionary<string, List<LoadedWidget>>(StringComparer.Ordinal);
            var index = 0;
            foreach (var placement in placements)
            {
                ct.ThrowIfCancellationRequested();
                registry.TryGet(placement.WidgetKey, out var widget);
                index++;
                void Decide(string code)
                {
                    composition?.SetTag("composition.decision_count", index);
                    if (index > 128) { composition?.SetTag("composition.decisions_truncated", true); return; }
                    composition?.AddEvent(new ActivityEvent("composition.decision", tags: new ActivityTagsCollection
                    {
                        ["widget.key"] = placement.WidgetKey, ["region.key"] = placement.RegionKey, ["module.key"] = widget?.Module ?? "unknown",
                        ["feature.key"] = widget?.RequiredFeature, ["process.key"] = widget?.ProcessKey, ["placement.index"] = index, ["placement.id"] = placement.Id == Guid.Empty ? null : placement.Id.ToString(), ["decision.code"] = code
                    }));
                }
                Activity? Start(string name) => UiDiagnostics.StartWidget(name, screenKey, placement.WidgetKey, placement.RegionKey)
                    ?.SetTag("placement.index", index).SetTag("process.key", widget?.ProcessKey);
                try
                {
                    object configuration;
                    using (var discovery = Start("widget.discover"))
                    {
                        if (!placement.IsVisible) { Decide("HiddenByLayout"); continue; }
                        if (widget is null) { Decide("DefinitionMissing"); continue; }
                        if (!registry.HasRegion(screenKey, placement.RegionKey) || !widget.SupportedRegions.Contains(placement.RegionKey))
                        { Decide("RegionMismatch"); continue; }
                        try
                        {
                            ScreenLayoutValidator.ValidateGeometry(placement);
                            configuration = widget.ReadConfiguration(placement.Configuration, placement.ConfigurationVersion);
                        }
                        catch (ArgumentException) { Decide("ConfigurationInvalid"); continue; }
                        if (widget.RequiredFeature is { } feature && features?.IsEnabled(feature) != true)
                        {
                            discovery?.SetTag("decision.code", "FeatureDisabled");
                            Decide("FeatureDisabled");
                            continue;
                        }
                        if (!widget.ContextCapability.IsInstanceOfType(context))
                        {
                            discovery?.SetTag("decision.code", "ContextMismatch");
                            Decide("ContextMismatch");
                            continue;
                        }
                        discovery?.SetTag("decision.code", "Applicable");
                    }
                    if (widget.IsApplicable is { } applies)
                    {
                        using var applicability = Start("widget.applicability");
                        var applicable = applies(context);
                        applicability?.SetTag("decision.code", applicable ? "Applicable" : "NotApplicable");
                        if (!applicable) { Decide("NotApplicable"); continue; }
                    }
                    using (var authorization = Start("widget.authorize"))
                    {
                        try
                        {
                            var allowed = await authorizer.IsAllowed(widget.Permission, widget.ResourceId(context), ct);
                            authorization?.SetTag("decision.code", allowed ? "Included" : "PermissionDenied");
                            if (!allowed) { Decide("PermissionDenied"); continue; }
                        }
                        catch (Exception exception) { UiDiagnostics.Failed(authorization, exception); throw; }
                    }
                    using var loading = Start("widget.load");
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        var model = await widget.LoadAsync(services, context, configuration, ct)
                            ?? throw new InvalidOperationException("Widget loaders must return a view model.");
                        if (!regions.TryGetValue(placement.RegionKey, out var region))
                            regions.Add(placement.RegionKey, region = []);
                        region.Add(new(widget.Key, widget.PartialView, model, index, placement.Id == Guid.Empty ? null : placement.Id,
                            selected.Persisted ? new(placement.ColumnStart, placement.ColumnSpan, placement.RowStart, placement.RowSpan) : null, widget.ProcessKey));
                        Decide("Included");
                    }
                    catch (Exception exception) { UiDiagnostics.Failed(loading, exception); throw; }
                }
                catch { Decide("Failed"); throw; }
            }
            composition?.SetTag("widget.included_count", regions.Values.Sum(r => r.Count));
            return new(screenKey, new ReadOnlyDictionary<string, IReadOnlyList<LoadedWidget>>(regions.ToDictionary(
                p => p.Key, p => (IReadOnlyList<LoadedWidget>)p.Value.AsReadOnly(), StringComparer.Ordinal)), selected.Persisted);
        }
        catch (Exception exception) { UiDiagnostics.Failed(composition, exception); throw; }
    }
}
