using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Schema;
using DERP.Abstractions;

namespace DERP.UserInterfaceManagement;

/// <summary>Authorized definition inspection, not business data export or executable action discovery.</summary>
public sealed class UiCapabilityQueries(UiCapabilityRegistry registry, IOperationAuthorizer authorizer, IUiFeatureAvailability features)
{
    private static readonly HashSet<string> Kinds = new(["screen", "widget", "field", "action", "context", "template", "region", "composition"], StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<Type, JsonElement> Schemas = new();
    private static JsonElement Schema(Type type) => Schemas.GetOrAdd(type, t =>
    {
        var node = UiJson.Options.GetJsonSchemaAsNode(t);
        var json = node.ToJsonString();
        if (json.Length > 65536) throw new InvalidOperationException("Registered UI schema exceeds its size bound.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        return document.RootElement.Clone();
    });

    public async Task<UiCapabilitySnapshot> ListAsync(UiCapabilityQuery query, CancellationToken ct)
    {
        await Require(ct);
        if (query.Limit is < 1 or > 100 || query.Offset is < 0 or > 100000 || query.Search?.Length > 200
            || query.Module?.Length > 120 || query.Context?.Length > 120 || query.Kind is { } kind && !Kinds.Contains(kind)
            || query.Adoption is { } adoption && !Enum.IsDefined(adoption)) throw new ArgumentException("Invalid capability query bounds or filter.");
        var rows = await Build(ct);
        var search = query.Search?.Trim();
        var matching = rows.Where(r => (query.Kind is null || r.Kind == query.Kind)
            && (query.Module is null || r.Module == query.Module) && (query.Adoption is null || r.Adoption == query.Adoption)
            && (query.Context is null || r.Kind == "context" && r.Key == query.Context || r.Related.Any(l => l.Kind == "context" && l.Key == query.Context))
            && (string.IsNullOrEmpty(search) || new[] { r.Key, r.Name, r.Description, r.Module }.Any(v => v.Contains(search, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal).ToArray();
        return new("1", matching.Length, query.Limit, query.Offset, Array.AsReadOnly(matching.Skip(query.Offset).Take(query.Limit).ToArray()));
    }
    public async Task<UiCapabilitySummary> GetAsync(string kind, string key, CancellationToken ct)
    {
        await Require(ct);
        if (!Kinds.Contains(kind) || string.IsNullOrWhiteSpace(key) || key.Length > 400) throw new ArgumentException("Invalid capability identity.");
        return (await Build(ct)).SingleOrDefault(r => r.Kind == kind && r.Key == key)
            ?? throw new KeyNotFoundException("Capability was not found.");
    }
    private async Task Require(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) throw new UnauthorizedAccessException("UI registry inspection denied.");
    }
    private async Task<IReadOnlyList<UiCapabilitySummary>> Build(CancellationToken ct)
    {
        registry.Validate();
        var rows = new List<UiCapabilitySummary>();
        var screens = registry.Screens.All();
        async Task<UiAvailability> Availability(IEnumerable<string> permissions, bool needsContext = false, string? feature = null)
        {
            if (feature is not null && !features.IsEnabled(feature)) return UiAvailability.Disabled;
            if (needsContext) return UiAvailability.NeedsContext;
            foreach (var permission in permissions)
                if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) return UiAvailability.Denied;
            return UiAvailability.Available;
        }
        void Add(string kind, string key, string name, string module, string description, UiAdoption adoption,
            UiAvailability availability, IReadOnlyList<string> permissions, IEnumerable<UiCapabilityReference> related, object details) =>
            rows.Add(new(kind, key, name, module, description, adoption, availability, Array.AsReadOnly(permissions.ToArray()),
                Array.AsReadOnly(related.Distinct().OrderBy(l => l.Kind, StringComparer.Ordinal).ThenBy(l => l.Key, StringComparer.Ordinal).ToArray()), UiJson.Object(details)));
        IEnumerable<UiCapabilityReference> WidgetContexts(WidgetDefinition widget) => registry.Contexts.All
            .Where(c => c.Capabilities.Any(cap => widget.ContextCapability.IsAssignableFrom(cap.Capability)))
            .Select(c => new UiCapabilityReference("context", c.Key));
        string OwnerModule(string kind, string key) => kind == "widget" ? registry.Widgets.Get(key).Module : registry.Screens.Address(key)?.Module ?? "DERP.Host";
        IEnumerable<UiCapabilityReference> OwnerReferences(string kind, string key)
        {
            yield return new(kind, key);
            if (kind == "widget")
            {
                foreach (var context in WidgetContexts(registry.Widgets.Get(key))) yield return context;
            }
            else if (registry.Screens.Address(key) is { } address) yield return new("context", address.ContextKey);
        }
        foreach (var screen in screens)
        {
            ct.ThrowIfCancellationRequested();
            var address = registry.Screens.Address(screen.Key);
            var refs = new List<UiCapabilityReference>();
            if (address is not null) refs.Add(new("context", address.ContextKey));
            if (registry.Templates.Any(t => t.Key == screen.Template.ToLowerInvariant())) refs.Add(new("template", screen.Template.ToLowerInvariant()));
            var placements = registry.Widgets.ForScreen(screen.CompositionKey ?? screen.Key)
                .Concat(registry.Tabs.ForScreen(screen.Key).SelectMany(t => t.Placements)).ToArray();
            refs.AddRange(placements.Select(p => new UiCapabilityReference("widget", p.WidgetKey)));
            refs.AddRange(registry.Targets.Fields.Where(f => f.OwnerKind == "screen" && f.OwnerKey == screen.Key).Select(f => new UiCapabilityReference("field", UiTargetRegistry.Id(f.OwnerKind, f.OwnerKey, f.Key))));
            refs.AddRange(registry.Targets.Actions.Where(a => a.OwnerKind == "screen" && a.OwnerKey == screen.Key).Select(a => new UiCapabilityReference("action", UiTargetRegistry.Id(a.OwnerKind, a.OwnerKey, a.Key))));
            var regions = registry.Widgets.Regions(screen.CompositionKey ?? screen.Key);
            refs.AddRange(regions.Select(r => new UiCapabilityReference("region", screen.Key + ":" + r)));
            Add("screen", screen.Key, address?.Name ?? screen.Name, address?.Module ?? "DERP.Host", address?.Description ?? "Routed screen inventory; semantic addressing is not adopted.",
                address is null ? UiAdoption.InventoryOnly : UiAdoption.Addressable,
                address is null ? UiAvailability.NotDeclared : await Availability([address.Permission], address.Parameters.Count != 0, address.RequiredFeature),
                address is null ? [] : [address.Permission], refs, new
                {
                    screen.Id, screen.InventoryKey, screen.Technology, screen.Template, screen.CompositionKey, screen.Configurable, screen.Routes,
                    Context = address?.ContextKey, Parameters = address?.Parameters, RequiredFeature = address?.RequiredFeature,
                    Tabs = registry.Tabs.ForScreen(screen.Key).Select(t => new { t.Key, t.Title, t.Permission, t.RequiredFeature, t.UsesRoleLayout }),
                    Regions = regions, Addressable = address is not null, TransientExecutionSupported = false
                });
            foreach (var region in regions)
                Add("region", screen.Key + ":" + region, region, address?.Module ?? "DERP.UserInterfaceManagement", "Registered screen composition region.", UiAdoption.Described,
                    UiAvailability.NeedsContext, [], [new("screen", screen.Key)], new { Screen = screen.Key, Region = region });
        }
        foreach (var widget in registry.Widgets.All)
        {
            var refs = WidgetContexts(widget).ToList();
            refs.AddRange(screens.Where(s => registry.Widgets.ForScreen(s.Key).Concat(registry.Tabs.ForScreen(s.Key).SelectMany(t => t.Placements)).Any(p => p.WidgetKey == widget.Key))
                .Select(s => new UiCapabilityReference("screen", s.Key)));
            refs.AddRange(registry.Targets.Fields.Where(f => f.OwnerKind == "widget" && f.OwnerKey == widget.Key).Select(f => new UiCapabilityReference("field", UiTargetRegistry.Id(f.OwnerKind, f.OwnerKey, f.Key))));
            refs.AddRange(registry.Targets.Actions.Where(a => a.OwnerKind == "widget" && a.OwnerKey == widget.Key).Select(a => new UiCapabilityReference("action", UiTargetRegistry.Id(a.OwnerKind, a.OwnerKey, a.Key))));
            Add("widget", widget.Key, widget.DisplayName, widget.Module, widget.Usage.Requirements,
                widget.Usage.Interaction == WidgetInteraction.NotDeclared ? UiAdoption.InventoryOnly : UiAdoption.Described,
                await Availability([widget.Permission], true, widget.RequiredFeature), [widget.Permission], refs, new
                {
                    widget.SupportedRegions, widget.RequiredFeature, widget.ConfigurationVersion, ConfigurationSchema = Schema(widget.ConfigurationType),
                    widget.Usage, HasApplicabilityRule = widget.IsApplicable is not null, AvailabilityRequiresResource = true,
                    ContextCapabilities = refs.Where(r => r.Kind == "context").Select(r => r.Key)
                });
        }
        foreach (var field in registry.Targets.Fields)
            Add("field", UiTargetRegistry.Id(field.OwnerKind, field.OwnerKey, field.Key), field.Name, OwnerModule(field.OwnerKind, field.OwnerKey), field.Description,
                UiAdoption.Described, await Availability(field.Permissions, field.RequiresResourceContext || field.OwnerKind == "widget" || registry.Screens.Address(field.OwnerKey)?.Parameters.Count > 0), field.Permissions,
                OwnerReferences(field.OwnerKind, field.OwnerKey), new { field.Key, field.OwnerKind, field.OwnerKey, field.ValueKind, field.Input, field.Required, field.Presence, field.RequiresResourceContext });
        foreach (var action in registry.Targets.Actions)
            Add("action", UiTargetRegistry.Id(action.OwnerKind, action.OwnerKey, action.Key), action.Name, OwnerModule(action.OwnerKind, action.OwnerKey), action.Description,
                UiAdoption.Described, await Availability(action.Permissions, action.OwnerKind == "widget" || registry.Screens.Address(action.OwnerKey)?.Parameters.Count > 0), action.Permissions,
                OwnerReferences(action.OwnerKind, action.OwnerKey), new { action.Key, action.OwnerKind, action.OwnerKey, action.Kind, action.ExistingHandler, action.Effects,
                    InputSchema = action.InputType is null ? (JsonElement?)null : Schema(action.InputType), ExecutableThroughDiscovery = false });
        foreach (var context in registry.Contexts.All)
            Add("context", context.Key, context.Key, "DERP.UserInterfaceManagement", "Typed server-resolved context; entity values are never accepted from callers or returned by discovery.", UiAdoption.Described,
                UiAvailability.NeedsContext, [], registry.Screens.Addresses.Where(a => a.ContextKey == context.Key).Select(a => new UiCapabilityReference("screen", a.Key)),
                new { ArgumentsSchema = Schema(context.ArgumentType), Capabilities = context.Capabilities.Select(c => c.Key), ReturnsBusinessData = false });
        foreach (var template in registry.Templates)
            Add("template", template.Key, template.Name, "DERP.UserInterfaceManagement", template.Description, UiAdoption.Described, UiAvailability.Available, [],
                screens.Where(s => s.Template.Equals(template.Key, StringComparison.OrdinalIgnoreCase)).Select(s => new UiCapabilityReference("screen", s.Key)), new { TransientExecutionSupported = false });
        Add("composition", "transient", "Transient composition", "DERP.UserInterfaceManagement", "Future overlay/standalone request contract, not an executable capability.", UiAdoption.Described,
            UiAvailability.NotImplemented, [], [], new { Contract = TransientCompositionDescriptor.Current, RequestSchema = Schema(typeof(TransientCompositionRequest)) });
        return rows.AsReadOnly();
    }
}
