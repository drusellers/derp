using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.UserInterfaceManagement;

[JsonConverter(typeof(JsonStringEnumConverter<UiAvailability>))]
public enum UiAvailability { Available, Denied, Disabled, NeedsContext, NotDeclared, NotImplemented }
[JsonConverter(typeof(JsonStringEnumConverter<UiAdoption>))]
public enum UiAdoption { InventoryOnly, Addressable, Described }
public sealed record UiCapabilitySummary(string Kind, string Key, string Name, string Module, string Description,
    UiAdoption Adoption, UiAvailability Availability, IReadOnlyList<string> Permissions,
    IReadOnlyList<UiCapabilityReference> Related, JsonElement Details);
public sealed record UiCapabilityReference(string Kind, string Key);
public sealed record UiCapabilitySnapshot(string SchemaVersion, int Total, int Limit, int Offset,
    IReadOnlyList<UiCapabilitySummary> Items);
public sealed record UiCapabilityQuery(string? Search = null, string? Kind = null, string? Module = null,
    string? Context = null, UiAdoption? Adoption = null, int Limit = 50, int Offset = 0);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScreenAddress(string Screen, JsonElement? Context = null, string? Tab = null);
public sealed record ScreenAddressResult(string Screen, string Url, string? Tab, IReadOnlyList<string> Capabilities);
public sealed record ScreenRouteParameter(string Name, string RouteName, string ValueKind = "uuid");
public sealed record ScreenAddressDefinition(string Key, string InventoryId, string Name, string Module,
    string Description, NavigationTarget Target, string ContextKey, IReadOnlyList<ScreenRouteParameter> Parameters,
    string Permission, string? RequiredFeature = null);
public sealed record ContextCapabilityDefinition(string Key, Type Capability);
public sealed record ScreenContextDefinition(string Key, Type ArgumentType, IReadOnlyList<ContextCapabilityDefinition> Capabilities);
public sealed record ResolvedScreenContext(object Value, Guid ResourceId);
public interface IScreenContextAdapter
{
    string Key { get; }
    Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct);
}
public interface IScreenRouteAdapter
{
    string Generate(NavigationTarget target, IReadOnlyDictionary<string, object?> values);
}
public sealed record ScreenTemplateDefinition(string Key, string Name, string Description);

/// <summary>Public schema generation is restricted to registered contracts, never caller-selected CLR types.</summary>
public static class UiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 32,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter() }
    };
    public static JsonElement Object(object value) => JsonSerializer.SerializeToElement(value, Options);
}
