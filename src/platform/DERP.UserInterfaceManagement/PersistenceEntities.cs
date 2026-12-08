using DERP.Data;

// CLR identities are retained for historical EF migrations; ownership is UserInterfaceManagement.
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

public sealed class WorkspaceNavigation : Entity<Guid>
{
    public const string SingletonId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
    public int FormatVersion { get; set; } = 1;
    public string Payload { get; set; } = "{}";
}

/// <summary>A public workspace presentation preference, never an IAM role/permission assignment.</summary>
public sealed class RoleLayoutOverride : Entity<Guid>
{
    public string ScreenKey { get; set; } = "";
    public string RoleKey { get; set; } = "";
    public Guid? LayoutId { get; set; }
}
