using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

public sealed class ScreenContextRegistry
{
    private readonly FrozenDictionary<string, ScreenContextDefinition> definitions;
    public ScreenContextRegistry(IEnumerable<ScreenContextDefinition> definitions)
    {
        var all = definitions.Select(d => d with { Capabilities = Array.AsReadOnly(d.Capabilities.ToArray()) }).ToArray();
        foreach (var d in all)
        {
            WidgetRegistry.RequireKey(d.Key);
            if (!d.ArgumentType.IsClass || d.Capabilities.Count == 0 || d.Capabilities.Select(c => c.Key).Distinct().Count() != d.Capabilities.Count)
                throw new ArgumentException("Contexts require typed arguments and unique capabilities.");
            foreach (var c in d.Capabilities)
            {
                WidgetRegistry.RequireKey(c.Key);
                if (!c.Capability.IsInterface) throw new ArgumentException("Context capabilities must be interfaces.");
            }
        }
        if (all.Select(d => d.Key).Distinct().Count() != all.Length) throw new ArgumentException("Context keys must be unique.");
        if (all.SelectMany(d => d.Capabilities).GroupBy(c => c.Key, StringComparer.Ordinal).Any(g => g.Select(c => c.Capability).Distinct().Count() != 1))
            throw new ArgumentException("A capability ID must identify the same typed capability in every context.");
        this.definitions = all.ToFrozenDictionary(d => d.Key, StringComparer.Ordinal);
    }
    public IReadOnlyList<ScreenContextDefinition> All => definitions.Values.OrderBy(d => d.Key, StringComparer.Ordinal).ToArray();
    public ScreenContextDefinition Get(string key) => definitions.TryGetValue(key, out var d) ? d : throw new KeyNotFoundException("Context is not registered.");
}
