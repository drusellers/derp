namespace DERP.UserInterfaceManagement;

public enum WidgetInteraction { NotDeclared, Display, Input, Action, Composite }
public sealed record WidgetSubmissionDefinition(string ActionKey, string Handler, string FormOwnership,
    bool RequiresAntiforgery, string ConcurrencyRequirement, string ValidationRedisplay, string RedirectConvention);
public sealed record WidgetUsageDefinition(WidgetInteraction Interaction, bool Portable, bool StandaloneSupported,
    string Requirements, WidgetSubmissionDefinition? Submission = null)
{
    public static WidgetUsageDefinition NotDeclared { get; } = new(WidgetInteraction.NotDeclared, false, false,
        "Portability and standalone interaction have not been adopted.");
    public static WidgetUsageDefinition Display { get; } = new(WidgetInteraction.Display, true, false,
        "Requires its registered typed context, authorized data reads and supported host region. No standalone renderer or inline edit form.");
}

public enum TransientCompositionMode { Overlay, Standalone }
/// <summary>Future request shape only. There is no accepting execution/storage endpoint.</summary>
public sealed record TransientCompositionRequest(int Version, TransientCompositionMode Mode,
    ScreenAddress Host, string? Template, IReadOnlyList<TransientPlacementDescriptor> Placements);
// The same PlacementWrite fields, made explicit for this non-executable contract. No optional
// Undefined JsonElement default (which .NET's schema exporter cannot serialize).
public sealed record TransientPlacementDescriptor(Guid Id, string WidgetKey, string RegionKey, int SortOrder,
    System.Text.Json.JsonElement Configuration, int ConfigurationVersion, bool IsVisible,
    int? ColumnStart, int ColumnSpan, int? RowStart, int RowSpan);
public sealed record TransientCompositionDescriptor(int Version, bool ExecutionSupported, int MaximumPlacements,
    int MaximumConfigurationBytes, string OwnershipRequirement, string ExpirationRequirement, string ValidationRequirement)
{
    public static TransientCompositionDescriptor Current { get; } = new(1, false, 128, 16384,
        "Future execution must be bound to the authenticated user/authorized session; never a workspace permission grant.",
        "Future execution requires explicit bounded expiry and may not alter saved layouts or role assignments.",
        "Future execution must validate registered template/host, typed server-resolved context, widget/region support, configuration versions, geometry, feature availability and resource authorization.");
}
