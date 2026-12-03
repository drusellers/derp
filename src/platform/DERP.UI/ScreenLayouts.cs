using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Data;

namespace DERP.UI;

public sealed class ScreenLayout : Entity<Guid>
{
    public string ScreenKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string Scope { get; set; } = "global";
    public bool IsDefault { get; set; }
    public List<WidgetPlacement> Placements { get; set; } = [];
}
public sealed class WidgetPlacement
{
    public Guid Id { get; set; }
    public Guid LayoutId { get; set; }
    public string WidgetKey { get; set; } = "";
    public string RegionKey { get; set; } = "";
    public int SortOrder { get; set; }
    public int? ColumnStart { get; set; }
    public int ColumnSpan { get; set; } = 12;
    public int? RowStart { get; set; }
    public int RowSpan { get; set; } = 1;
    public string Configuration { get; set; } = "{}";
    public int ConfigurationVersion { get; set; } = 1;
    public bool IsVisible { get; set; } = true;
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlacementWrite(Guid Id, string WidgetKey, string RegionKey, int SortOrder = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JsonElement Configuration = default, int ConfigurationVersion = 1, bool IsVisible = true,
    int? ColumnStart = null, int ColumnSpan = 12, int? RowStart = null, int RowSpan = 1);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveScreenLayout(string ScreenKey, string Name, bool IsDefault, Guid? ExpectedVersion,
    IReadOnlyList<PlacementWrite> Placements);
public sealed record LayoutSelection(Guid Id, Guid Version);
public sealed record LayoutSummary(Guid Id, string Name, bool IsDefault, Guid Version);
public sealed record LayoutSnapshot(Guid Id, string ScreenKey, string Name, string Scope, bool IsDefault,
    Guid Version, DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt, IReadOnlyList<PlacementWrite> Placements);
public interface IScreenLayoutCatalog
{
    // Normalize/validate against code-owned screen/region/widget definitions; never execute a widget.
    IReadOnlyList<PlacementWrite> Normalize(string screenKey, IReadOnlyList<PlacementWrite> placements);
}
