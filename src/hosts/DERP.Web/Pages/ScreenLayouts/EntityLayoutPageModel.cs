using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.Processes;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.Receivables;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.ScreenLayouts;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(262144), RequestFormLimits(ValueCountLimit = 4096)]
public abstract class EntityLayoutPageModel(RecordScreenRegistry screens, RecordIdentityReader identities, ScreenLayoutStore layouts, WidgetRegistry registry,
    IOperationAuthorizer authorizer, IUiFeatureAvailability features) : WritePageModel
{
    [BindProperty] public LayoutInput Input { get; set; } = new();
    [BindProperty] public string? NewWidgetKey { get; set; }
    protected virtual string RequestedScreenKey => RouteData.Values["screenKey"]?.ToString() ?? "";
    public RecordScreenDefinition Screen { get; private set; } = null!;
    public string RecordName { get; private set; } = "";
    public string RecordNumber { get; private set; } = "";
    public string EditorTitle => Screen.EditorTitle;
    public Dictionary<string, string> EditorValues => Screen.EditorValues(Guid.Parse(RouteData.Values["id"]!.ToString()!));
    public IEnumerable<string> Regions(string key) => Definition(key)?.SupportedRegions.Where(r => r is "main" or "aside" or "summary" or "instructional").OrderBy(r => r).ToArray() ?? [];
    public string RoleKey { get; private set; } = "";
    public string RoleName => ErpRoles.Get(RoleKey).Name;
    public IReadOnlyList<WidgetDefinition> Widgets { get; private set; } = [];
    public string SourceLabel => Input.Source switch { "role" => "Role override", "global" => "Global default", _ => "Code defaults" };
    public WidgetDefinition? Definition(string? key) => key is not null && registry.TryGet(key, out var definition) ? definition : null;
    public bool Enabled(WidgetDefinition definition) => definition.RequiredFeature is not { } feature || features.IsEnabled(feature);
    public static bool Editable(WidgetDefinition definition) => definition.ConfigurationType == typeof(EmptyWidgetConfiguration)
        || definition.ConfigurationType == typeof(CustomerDetailsConfiguration) || definition.ConfigurationType == typeof(CustomerTermsConfiguration)
        || definition.ConfigurationType == typeof(InstructionalConfiguration);

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (await Load(id, ct) is { } failure) return failure;
        try
        {
            var state = await layouts.GetRoleLayoutEditState(Screen.Key, RoleKey, ct);
            var source = state.Layout?.Placements ?? ScreenLayoutResolver.CodeDefault(Screen.Key, registry).Placements;
            Input = new() { RoleKey = RoleKey, AssignmentVersion = state.Binding.Version, SourceLayoutId = state.Layout?.Id,
                SourceLayoutVersion = state.Layout?.Version, Source = state.Source, Rows = source.Select(Row).ToList() };
            NewWidgetKey = Widgets.FirstOrDefault(w => Enabled(w) && Editable(w))?.Key;
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (await Load(id, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        try
        {
            var saved = await TryWriteAsync(async () => await layouts.SaveRoleLayoutEdit(Screen.Key, RoleKey,
                new(Input.AssignmentVersion, Input.SourceLayoutId, Input.SourceLayoutVersion, Input.Rows.Select(Placement).ToArray()), ct));
            return saved ? RedirectToRoute(Screen.RouteName, new { id }) : Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostChangeAsync(Guid id, string change, CancellationToken ct)
    {
        if (await Load(id, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        if (change == "add")
        {
            var widget = Widgets.FirstOrDefault(w => w.Key == NewWidgetKey && Enabled(w) && Editable(w));
            if (widget is null || Input.Rows.Count >= 128) return BadRequest();
            Input.Rows.Add(new() { Id = Guid.NewGuid(), WidgetKey = widget.Key, ConfigurationVersion = widget.ConfigurationVersion,
                RegionKey = widget.SupportedRegions.Contains("main") ? "main" : Regions(widget.Key).First() });
        }
        else
        {
            var parts = change?.Split(':', 2);
            if (parts is not { Length: 2 } || !int.TryParse(parts[1], out var index) || index < 0 || index >= Input.Rows.Count) return BadRequest();
            if (parts[0] == "remove") Input.Rows.RemoveAt(index);
            else if (parts[0] == "up" && index > 0) (Input.Rows[index - 1], Input.Rows[index]) = (Input.Rows[index], Input.Rows[index - 1]);
            else if (parts[0] == "down" && index + 1 < Input.Rows.Count) (Input.Rows[index + 1], Input.Rows[index]) = (Input.Rows[index], Input.Rows[index + 1]);
            else return BadRequest();
        }
        // Indexes changed: don't let tag helpers redisplay stale ModelState values under new rows.
        ModelState.Clear();
        return Page();
    }
    public async Task<IActionResult> OnPostResetAsync(Guid id, CancellationToken ct)
    {
        if (await Load(id, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        try
        {
            var saved = await TryWriteAsync(async () => await layouts.SaveRoleOverride(Screen.Key, RoleKey,
                new(null, Input.AssignmentVersion), ct));
            return saved ? RedirectToRoute(Screen.RouteName, new { id }) : Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private async Task<IActionResult?> Load(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)
            || !await authorizer.IsAllowed("ManageScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        var screen = screens.Find(RequestedScreenKey);
        if (screen is null) return NotFound();
        Screen = screen;
        RecordIdentity? identity;
        try { identity = await identities.Read(screen, id, ct); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        if (identity is null) return NotFound();
        RecordName = identity.Name;
        RecordNumber = identity.Number;
        RoleKey = WorkspaceRole.Resolve(Request).Id;
        Widgets = registry.Regions(Screen.Key).SelectMany(region => registry.ForContext(Screen.ContextType, region))
            .DistinctBy(widget => widget.Key).OrderBy(widget => widget.DisplayName, StringComparer.Ordinal).ToArray();
        if (Input.Rows is null || Input.Rows.Count > 128 || Input.Rows.Any(r => r is null)) return BadRequest();
        return null;
    }
    private bool SameRole()
    {
        if (Input.RoleKey == RoleKey) return true;
        Response.StatusCode = 409;
        ModelState.AddModelError("", "Work as changed. Reload this editor before saving. Your edits have not been saved.");
        return false;
    }
    private LayoutRow Row(PlacementWrite p)
    {
        var row = new LayoutRow { Id = p.Id == Guid.Empty ? Guid.NewGuid() : p.Id, WidgetKey = p.WidgetKey,
            IsVisible = p.IsVisible, RegionKey = p.RegionKey, ColumnStart = p.ColumnStart, ColumnSpan = p.ColumnSpan, RowStart = p.RowStart,
            RowSpan = p.RowSpan, ConfigurationVersion = p.ConfigurationVersion, ConfigurationValid = false };
        if (!registry.TryGet(p.WidgetKey, out var definition) || !Editable(definition) || !Regions(p.WidgetKey).Contains(p.RegionKey)) return row;
        try
        {
            var config = definition.ReadConfiguration(p.Configuration, p.ConfigurationVersion);
            if (config is CustomerDetailsConfiguration details) row.ShowContactDetails = details.ShowContactDetails;
            if (config is CustomerTermsConfiguration terms) row.ShowCreditLimit = terms.ShowCreditLimit;
            if (config is InstructionalConfiguration instruction) row.ShowObjectives = instruction.ShowObjectives;
            row.ConfigurationValid = true;
        }
        catch (ArgumentException) { }
        return row;
    }
    private PlacementWrite Placement(LayoutRow row, int index)
    {
        if (!row.ConfigurationValid || string.IsNullOrEmpty(row.WidgetKey) || !registry.TryGet(row.WidgetKey, out var definition) || !Widgets.Contains(definition) || !Editable(definition)
            || row.ConfigurationVersion != definition.ConfigurationVersion)
            throw new ArgumentException("Remove widgets with unsupported configuration before saving, or use the inherited layout.");
        var config = definition.ConfigurationType == typeof(CustomerDetailsConfiguration)
            ? JsonSerializer.SerializeToElement(new { showContactDetails = row.ShowContactDetails })
            : definition.ConfigurationType == typeof(CustomerTermsConfiguration)
                ? JsonSerializer.SerializeToElement(new { showCreditLimit = row.ShowCreditLimit })
                : definition.ConfigurationType == typeof(InstructionalConfiguration)
                    ? JsonSerializer.SerializeToElement(new { showObjectives = row.ShowObjectives }) : JsonSerializer.SerializeToElement(new { });
        return new(row.Id, row.WidgetKey, row.RegionKey, index * 100, config, row.ConfigurationVersion, row.IsVisible,
            row.ColumnStart, row.ColumnSpan, row.RowStart, row.RowSpan);
    }
}
public sealed class LayoutInput
{
    [Required] public string RoleKey { get; set; } = "";
    public Guid? AssignmentVersion { get; set; }
    public Guid? SourceLayoutId { get; set; }
    public Guid? SourceLayoutVersion { get; set; }
    public string Source { get; set; } = "code";
    public List<LayoutRow> Rows { get; set; } = [];
}
public sealed class LayoutRow
{
    public Guid Id { get; set; }
    public string WidgetKey { get; set; } = "";
    public string RegionKey { get; set; } = "main";
    public int ConfigurationVersion { get; set; } = 1;
    public bool ConfigurationValid { get; set; } = true;
    public bool IsVisible { get; set; } = true;
    [Range(1, 12)] public int? ColumnStart { get; set; }
    [Range(1, 12)] public int ColumnSpan { get; set; } = 12;
    [Range(1, 1000)] public int? RowStart { get; set; }
    [Range(1, 1000)] public int RowSpan { get; set; } = 1;
    public bool ShowContactDetails { get; set; } = true;
    public bool ShowCreditLimit { get; set; } = true;
    public bool ShowObjectives { get; set; } = true;
}
