using System.Text.Json;
using System.Text.Json.Serialization;
using DERP.Data;

namespace DERP.UserInterfaceManagement;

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
public interface IScreenLayoutValidator
{
    // Normalize/validate against code-owned screen/region/widget definitions; never execute a widget.
    IReadOnlyList<PlacementWrite> Normalize(string screenKey, IReadOnlyList<PlacementWrite> placements);
}
