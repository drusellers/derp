using System.Collections.Frozen;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DERP.UserInterfaceManagement;

public interface IWidgetLoader<in TContext, TModel>
{
    Task<TModel> LoadAsync(TContext context, CancellationToken ct);
}
public interface IConfiguredWidgetLoader<in TContext, in TConfiguration, TModel>
{
    Task<TModel> LoadAsync(TContext context, TConfiguration configuration, CancellationToken ct);
}
public sealed class EmptyWidgetConfiguration;

/// <summary>Code-owned metadata and configuration schema; never a database-defined rendering implementation.</summary>
public sealed class WidgetDefinition
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 8 };
    private WidgetDefinition(string key, string displayName, string module, string partialView, Type contextCapability,
        string permission, string? feature, IEnumerable<string> regions, Type configurationType, int configurationVersion,
        Func<JsonElement, object> parse, Func<object, Guid> resourceId,
        Func<IServiceProvider, object, object, CancellationToken, Task<object>> load,
        string? processKey, Func<object, bool>? applicable)
    {
        Key = key; DisplayName = displayName; Module = module; PartialView = partialView; ContextCapability = contextCapability;
        Permission = permission; RequiredFeature = feature; SupportedRegions = regions.ToFrozenSet(StringComparer.Ordinal);
        ConfigurationType = configurationType; ConfigurationVersion = configurationVersion; Parse = parse; ResourceId = resourceId; LoadAsync = load;
        ProcessKey = processKey; IsApplicable = applicable;
    }
    public WidgetUsageDefinition Usage { get; init; } = WidgetUsageDefinition.NotDeclared;
    public string Key { get; }
    public string DisplayName { get; }
    /// <summary>Canonical owning project name (for example DERP.Customers), not a widget-key prefix or permission.</summary>
    public string Module { get; }
    public string? ProcessKey { get; }
    internal Func<object, bool>? IsApplicable { get; }
    public string PartialView { get; }
    public Type ContextCapability { get; }
    public string Permission { get; }
    public string? RequiredFeature { get; }
    public IReadOnlySet<string> SupportedRegions { get; }
    public Type ConfigurationType { get; }
    public int ConfigurationVersion { get; }
    private Func<JsonElement, object> Parse { get; }
    internal Func<object, Guid> ResourceId { get; }
    internal Func<IServiceProvider, object, object, CancellationToken, Task<object>> LoadAsync { get; }

    public object ReadConfiguration(JsonElement configuration, int version)
    {
        if (version != ConfigurationVersion) throw new ArgumentException("Unsupported widget configuration version.");
        if (configuration.ValueKind == JsonValueKind.Undefined) configuration = JsonSerializer.SerializeToElement(new { });
        if (configuration.ValueKind != JsonValueKind.Object || configuration.GetRawText().Length > 16384)
            throw new ArgumentException("Widget configuration must be a bounded JSON object.");
        try { return Parse(configuration); }
        catch (JsonException) { throw new ArgumentException("Invalid widget configuration."); }
    }
    public JsonElement Normalize(JsonElement configuration, int version) =>
        JsonSerializer.SerializeToElement(ReadConfiguration(configuration, version), ConfigurationType, Json);

    public static WidgetDefinition Create<TContext, TModel, TLoader>(string key, string displayName, string module,
        string partialView, string permission, IEnumerable<string> supportedRegions, Func<TContext, Guid> resourceId, string? requiredFeature = null,
        string? processKey = null, Func<TContext, bool>? applicable = null, WidgetUsageDefinition? usage = null)
        where TLoader : class, IWidgetLoader<TContext, TModel> where TModel : class =>
        new(key, displayName, module, partialView, typeof(TContext), permission, requiredFeature, supportedRegions,
            typeof(EmptyWidgetConfiguration), 1, e => e.Deserialize<EmptyWidgetConfiguration>(Json)!,
            c => resourceId((TContext)c), async (s, c, _, ct) => await s.GetRequiredService<TLoader>().LoadAsync((TContext)c, ct),
            processKey, applicable is null ? null : c => applicable((TContext)c)) { Usage = usage ?? WidgetUsageDefinition.NotDeclared };

    public static WidgetDefinition Configured<TContext, TConfiguration, TModel, TLoader>(string key, string displayName, string module,
        string partialView, string permission, IEnumerable<string> supportedRegions, Func<TContext, Guid> resourceId,
        string? requiredFeature = null, int configurationVersion = 1, string? processKey = null, Func<TContext, bool>? applicable = null, WidgetUsageDefinition? usage = null)
        where TLoader : class, IConfiguredWidgetLoader<TContext, TConfiguration, TModel> where TConfiguration : class, new() where TModel : class =>
        new(key, displayName, module, partialView, typeof(TContext), permission, requiredFeature, supportedRegions,
            typeof(TConfiguration), configurationVersion, e => e.Deserialize<TConfiguration>(Json)!,
            c => resourceId((TContext)c), async (s, c, config, ct) => await s.GetRequiredService<TLoader>().LoadAsync((TContext)c, (TConfiguration)config, ct),
            processKey, applicable is null ? null : c => applicable((TContext)c)) { Usage = usage ?? WidgetUsageDefinition.NotDeclared };
}
public sealed record ScreenDefinition(string Key, IReadOnlyList<string> Regions);
public sealed record DefaultWidgetPlacement(string ScreenKey, string RegionKey, string WidgetKey, int SortOrder = 0);
public sealed record WidgetGeometry(int? ColumnStart = null, int ColumnSpan = 12, int? RowStart = null, int RowSpan = 1);
public sealed record LoadedWidget(string Key, string PartialView, object Model, int PlacementIndex = 0, Guid? PlacementId = null, WidgetGeometry? Geometry = null, string? ProcessKey = null);
public sealed record ComposedScreen(string ScreenKey, IReadOnlyDictionary<string, IReadOnlyList<LoadedWidget>> Regions, bool GridLayout = false);
