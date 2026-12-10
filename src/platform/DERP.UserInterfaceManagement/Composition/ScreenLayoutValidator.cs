using System.Text;
using DERP.UserInterfaceManagement;

namespace DERP.UserInterfaceManagement;

public sealed class ScreenLayoutValidator(WidgetRegistry registry, RecordScreenRegistry? records = null, CollectionScreenRegistry? collections = null) : IScreenLayoutValidator
{
    public IReadOnlyList<PlacementWrite> Normalize(string screenKey, IReadOnlyList<PlacementWrite> placements)
    {
        if (!registry.HasScreen(screenKey)) throw new ArgumentException("Unknown code-defined screen.");
        if (placements is null || placements.Count > 128 || placements.Any(p => p is null || p.Id == Guid.Empty)
            || placements.Select(p => p.Id).Distinct().Count() != placements.Count)
            throw new ArgumentException("At most 128 uniquely identified placements are allowed.");
        return Array.AsReadOnly(placements.Select(p =>
        {
            if (!registry.HasRegion(screenKey, p.RegionKey) || !registry.TryGet(p.WidgetKey, out var widget)
                || !widget.SupportedRegions.Contains(p.RegionKey)
                || records?.Find(screenKey) is { } record && !widget.ContextCapability.IsAssignableFrom(record.ContextType)
                || collections?.Find(screenKey) is { } collection && !widget.ContextCapability.IsAssignableFrom(collection.ContextType)) throw new ArgumentException("Unknown widget or unsupported screen region.");
            ValidateGeometry(p);
            var config = widget.Normalize(p.Configuration, p.ConfigurationVersion);
            if (Encoding.UTF8.GetByteCount(config.GetRawText()) > 16384) throw new ArgumentException("Widget configuration is too large.");
            return p with { Configuration = config };
        }).ToArray());
    }
    public static void ValidateGeometry(PlacementWrite p)
    {
        if (p.ColumnSpan is < 1 or > 12 || p.RowSpan is < 1 or > 1000
            || p.ColumnStart is { } c && (c < 1 || c > 12 || (long)c + p.ColumnSpan > 13)
            || p.RowStart is { } r && (r < 1 || r > 1000 || (long)r + p.RowSpan > 1001))
            throw new ArgumentException("Invalid widget grid coordinates.");
    }
}
