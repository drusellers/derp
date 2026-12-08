using System.Text.Json;
using DERP.Abstractions;

namespace DERP.UserInterfaceManagement;

/// <summary>Navigation checks only. Business actions must authorize and validate again.</summary>
public sealed class ScreenAddressResolver(ScreenRegistry screens, ScreenContextRegistry contexts, ScreenTabRegistry tabs,
    IEnumerable<IScreenContextAdapter> adapters, IScreenRouteAdapter routes, IOperationAuthorizer authorizer, IUiFeatureAvailability features)
{
    public async Task<ScreenAddressResult> ResolveAsync(ScreenAddress request, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        WidgetRegistry.RequireKey(request.Screen);
        var definition = screens.Address(request.Screen) ?? throw new KeyNotFoundException("Screen is not addressable.");
        if (definition.RequiredFeature is { } feature && !features.IsEnabled(feature)) throw new KeyNotFoundException("Screen is unavailable.");
        var arguments = request.Context is { ValueKind: not JsonValueKind.Undefined } valueContext ? valueContext : UiJson.Object(new { });
        if (arguments.ValueKind != JsonValueKind.Object || arguments.GetRawText().Length > 2048) throw new ArgumentException("Context must be a bounded object.");
        var supplied = arguments.EnumerateObject().ToArray();
        if (supplied.Length != definition.Parameters.Count || supplied.Select(p => p.Name).Distinct().Count() != supplied.Length
            || supplied.Any(p => !definition.Parameters.Any(d => d.Name == p.Name))) throw new ArgumentException("Supply exactly the declared context parameters.");
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var p in definition.Parameters)
        {
            var value = arguments.GetProperty(p.Name);
            if (value.ValueKind != JsonValueKind.String || !Guid.TryParseExact(value.GetString(), "D", out var id) || id == Guid.Empty)
                throw new ArgumentException("Context identifiers must be nonempty UUIDs.");
            values.Add(p.RouteName, id);
        }
        var contextDefinition = contexts.Get(definition.ContextKey);
        var matches = adapters.Where(a => a.Key == definition.ContextKey).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Context needs exactly one registered host adapter.");
        var resolved = await matches[0].ResolveAsync(arguments, ct);
        if (contextDefinition.Capabilities.Any(c => !c.Capability.IsInstanceOfType(resolved.Value)))
            throw new InvalidOperationException("Context adapter did not provide its declared capabilities.");
        if (!await authorizer.IsAllowed(definition.Permission, resolved.ResourceId, ct)) throw new UnauthorizedAccessException();
        var declared = tabs.ForScreen(definition.Key);
        string? selected = null;
        if (declared.Count != 0)
        {
            var available = await tabs.AvailableAsync(definition.Key, resolved.Value, features, authorizer, ct);
            var active = available.SingleOrDefault(t => request.Tab is null ? t.UsesRoleLayout : t.Key == request.Tab)
                ?? throw new KeyNotFoundException("Tab is unavailable.");
            selected = active.Key;
            if (request.Tab is not null) values.Add("tab", active.Key);
        }
        else if (request.Tab is not null) throw new ArgumentException("Screen has no declared tabs.");
        return new(definition.Key, routes.Generate(definition.Target, values), selected,
            Array.AsReadOnly(contextDefinition.Capabilities.Select(c => c.Key).ToArray()));
    }
}
