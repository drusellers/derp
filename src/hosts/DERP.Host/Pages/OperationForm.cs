namespace DERP.Web.Pages;

// Presentation metadata only; command validation and execution remain module-owned.
public sealed record OperationForm(string Action, string Label, string Summary, string Guidance, string Afterwards)
{
    public string ChoiceLabel => $"{Label} — {Summary}";
}
public sealed record WorkflowHint(string Title, string Explanation,
    string? Page = null, Guid? DocumentId = null, string? Operation = null, Guid? SourceOrderId = null, string? Finance = null, string? Fragment = null);
public sealed record OperationSelector(Guid DocumentId, string HeadingId,
    IReadOnlyList<OperationForm> Forms, string SelectedAction,
    IReadOnlyDictionary<string, OperationAvailability>? Availability = null);
