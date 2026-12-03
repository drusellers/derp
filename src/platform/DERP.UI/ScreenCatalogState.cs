using Microsoft.EntityFrameworkCore;

namespace DERP.UI;

public sealed record ScreenCatalogSummary(string ScreenKey, int LayoutCount, Guid? DefaultLayoutId, DateTimeOffset? LastChanged);
public sealed record ScreenCatalogRole(string ScreenKey, string RoleKey, Guid? LayoutId, string? LayoutName, Guid Version);
public sealed record ScreenCatalogState(IReadOnlyList<ScreenCatalogSummary> Screens, IReadOnlyList<ScreenCatalogRole> Roles);

public sealed partial class ScreenLayoutStore
{
    /// <summary>Bounded, uncached presentation inventory. No placement payloads or business data.</summary>
    public async Task<ScreenCatalogState> CatalogState(IReadOnlyList<string> screenKeys, CancellationToken ct)
    {
        await Require("ReadScreenLayouts", Guid.Empty, ct);
        if (screenKeys.Count > 64 || screenKeys.Distinct().Count() != screenKeys.Count) throw new ArgumentException("Catalog supports at most 64 distinct screens per request.");
        foreach (var key in screenKeys) _ = catalog.Normalize(key, []);
        await using var db = Context();
        var summaries = await db.Layouts.AsNoTracking().Where(l => screenKeys.Contains(l.ScreenKey))
            .GroupBy(l => l.ScreenKey).Select(g => new ScreenCatalogSummary(g.Key, g.Count(),
                g.Where(l => l.IsDefault).Select(l => (Guid?)l.Id).FirstOrDefault(), g.Max(l => l.ModifiedAt ?? l.CreatedAt))).ToArrayAsync(ct);
        var roles = await (from role in db.RoleOverrides.AsNoTracking()
            join layout in db.Layouts.AsNoTracking() on role.LayoutId equals (Guid?)layout.Id into layouts
            from layout in layouts.DefaultIfEmpty()
            where screenKeys.Contains(role.ScreenKey)
            select new ScreenCatalogRole(role.ScreenKey, role.RoleKey, role.LayoutId, layout == null ? null : layout.Name, role.Version))
            .ToArrayAsync(ct);
        return new(summaries, roles);
    }
}
