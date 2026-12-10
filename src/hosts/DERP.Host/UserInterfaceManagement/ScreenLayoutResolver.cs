using DERP.UserInterfaceManagement;
using DERP.Web.Processes;

namespace DERP.Web.UserInterfaceManagement;

public sealed record ResolvedScreenLayout(string Key, bool Persisted, bool CacheHit, Guid? Version, IReadOnlyList<PlacementWrite> Placements,
    string? WorkspaceRole = null, string Source = "code");

/// <summary>Bounded immutable payloads only; every request probes the database selection/revision.</summary>
public sealed class ScreenLayoutCache(TimeProvider clock)
{
    private readonly object gate = new();
    private readonly Dictionary<LayoutSelection, (LayoutSnapshot Value, DateTimeOffset Added, int Size)> entries = [];
    private int bytes;
    private void Remove(LayoutSelection key) { if (entries.Remove(key, out var entry)) bytes -= entry.Size; }
    public LayoutSnapshot? Get(LayoutSelection key)
    {
        lock (gate)
        {
            if (entries.TryGetValue(key, out var entry) && clock.GetUtcNow() - entry.Added < TimeSpan.FromMinutes(1)) return entry.Value;
            Remove(key); return null;
        }
    }
    public void Put(LayoutSelection key, LayoutSnapshot value)
    {
        var size = 256 + value.Name.Length * 2 + value.Placements.Sum(p => 768 + 4 * global::System.Text.Encoding.UTF8.GetByteCount(p.Configuration.GetRawText()));
        if (size > 65536) return;
        lock (gate)
        {
            Remove(key);
            while (entries.Count >= 256 || bytes + size > 2097152) Remove(entries.MinBy(p => p.Value.Added).Key);
            entries[key] = (value, clock.GetUtcNow(), size);
            bytes += size;
        }
    }
}
public sealed class ScreenLayoutResolver(ScreenLayoutStore store, ScreenLayoutCache cache, WidgetRegistry registry, IHttpContextAccessor? http = null)
{
    public static ResolvedScreenLayout CodeDefault(string screenKey, WidgetRegistry registry) => new("code.default", false, false, null,
        Array.AsReadOnly(registry.ForScreen(screenKey).Select(p => new PlacementWrite(Guid.Empty, p.WidgetKey, p.RegionKey, p.SortOrder,
            ConfigurationVersion: registry.Get(p.WidgetKey).ConfigurationVersion)).ToArray()));
    public async Task<ResolvedScreenLayout> Resolve(string screenKey, CancellationToken ct)
    {
        var role = http?.HttpContext is { } context ? WorkspaceRole.Resolve(context.Request).Id : "sales";
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var effective = await store.EffectiveSelection(screenKey, role, ct);
            if (effective is null) return CodeDefault(screenKey, registry) with { WorkspaceRole = role };
            var selection = effective.Layout;
            if (cache.Get(selection) is { } cached)
                return new("database." + cached.Id.ToString("N"), true, true, cached.Version, cached.Placements, role, effective.Source);
            if (await store.Payload(selection, ct) is { } loaded)
            {
                cache.Put(selection, loaded);
                return new("database." + loaded.Id.ToString("N"), true, false, loaded.Version, loaded.Placements, role, effective.Source);
            }
        }
        throw new InvalidOperationException("Screen layout changed repeatedly; retry the request.");
    }
}
