using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

// UI availability only: this is not module installation, business-command enablement or authorization.
public sealed record UiFeature(string Key, bool Enabled = true);
public interface IUiFeatureAvailability
{
    bool IsEnabled(string key);
}
public sealed class CodeUiFeatures : IUiFeatureAvailability
{
    private readonly FrozenDictionary<string, bool> features;
    public CodeUiFeatures(IEnumerable<UiFeature> registrations)
    {
        var entries = registrations.ToArray();
        foreach (var entry in entries) WidgetRegistry.RequireKey(entry.Key);
        if (entries.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() != entries.Length)
            throw new ArgumentException("UI feature keys must be nonempty and unique.");
        features = entries.ToFrozenDictionary(f => f.Key, f => f.Enabled, StringComparer.Ordinal);
    }
    public bool IsEnabled(string key) => features.GetValueOrDefault(key);
}
