using System.Text.Json;
using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.ScreenLayouts;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(262144), RequestFormLimits(ValueCountLimit = 4096)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class CollectionModel(CollectionScreenRegistry screens, WidgetRegistry widgets, ScreenLayoutStore layouts,
    IOperationAuthorizer authorizer, IUiFeatureAvailability features) : WritePageModel
{
    [BindProperty] public LayoutInput Input { get; set; } = new();
    [BindProperty] public string? NewWidgetKey { get; set; }
    public CollectionScreenDefinition Screen { get; private set; } = null!;
    public string RoleKey { get; private set; } = "";
    public string RoleName => ErpRoles.Get(RoleKey).Name;
    public IReadOnlyList<WidgetDefinition> Widgets { get; private set; } = [];
    public IEnumerable<string> Regions(string key) => Widgets.FirstOrDefault(w => w.Key == key)?.SupportedRegions
        .Where(r => widgets.HasRegion(Screen.Key, r)).Order().ToArray() ?? [];
    public bool Enabled(WidgetDefinition widget) => widget.RequiredFeature is null || features.IsEnabled(widget.RequiredFeature);

    private async Task<IActionResult?> Load(string screenKey, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct)
            || !await authorizer.IsAllowed("ManageScreenLayouts", Guid.Empty, ct)) return StatusCode(403);
        var screen = screens.Find(screenKey);
        if (screen is null) return NotFound();
        if (!await authorizer.IsAllowed(screen.ReadPermission, Guid.Empty, ct)) return StatusCode(403);
        Screen = screen;
        RoleKey = WorkspaceRole.Resolve(Request).Id;
        Widgets = widgets.Regions(screen.Key).SelectMany(r => widgets.ForContext(screen.ContextType, r))
            .DistinctBy(w => w.Key).OrderBy(w => w.DisplayName).ToArray();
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
    public async Task<IActionResult> OnGetAsync(string screenKey, CancellationToken ct)
    {
        if (await Load(screenKey, ct) is { } failure) return failure;
        try
        {
            var state = await layouts.GetRoleLayoutEditState(screenKey, RoleKey, ct);
            var source = state.Layout?.Placements ?? DERP.Web.UserInterfaceManagement.ScreenLayoutResolver.CodeDefault(screenKey, widgets).Placements;
            Input = new() { RoleKey = RoleKey, AssignmentVersion = state.Binding.Version, SourceLayoutId = state.Layout?.Id,
                SourceLayoutVersion = state.Layout?.Version, Source = state.Source,
                Rows = source.Select(p => new LayoutRow { Id = p.Id == Guid.Empty ? Guid.NewGuid() : p.Id,
                    WidgetKey = p.WidgetKey, RegionKey = p.RegionKey, IsVisible = p.IsVisible,
                    ConfigurationVersion = p.ConfigurationVersion, ConfigurationValid = IsSupported(p),
                    ColumnStart = p.ColumnStart, ColumnSpan = p.ColumnSpan, RowStart = p.RowStart, RowSpan = p.RowSpan }).ToList() };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private bool IsSupported(PlacementWrite p)
    {
        var widget = Widgets.FirstOrDefault(w => w.Key == p.WidgetKey);
        if (widget is null || widget.ConfigurationType != typeof(EmptyWidgetConfiguration) || !Regions(p.WidgetKey).Contains(p.RegionKey)) return false;
        try { widget.ReadConfiguration(p.Configuration, p.ConfigurationVersion); return true; }
        catch (ArgumentException) { return false; }
    }
    public async Task<IActionResult> OnPostAsync(string screenKey, CancellationToken ct)
    {
        if (await Load(screenKey, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        try
        {
            var saved = await TryWriteAsync(async () =>
            {
                var placements = Input.Rows.Select((r, i) =>
                {
                    var p = new PlacementWrite(r.Id, r.WidgetKey, r.RegionKey, i * 100, JsonSerializer.SerializeToElement(new { }),
                        r.ConfigurationVersion, r.IsVisible, r.ColumnStart, r.ColumnSpan, r.RowStart, r.RowSpan);
                    if (!r.ConfigurationValid || !IsSupported(p)) throw new ArgumentException("Remove unsupported placements before saving, or use the inherited layout.");
                    return p;
                }).ToArray();
                await layouts.SaveRoleLayoutEdit(screenKey, RoleKey,
                    new(Input.AssignmentVersion, Input.SourceLayoutId, Input.SourceLayoutVersion, placements), ct);
            });
            return saved ? RedirectToPage(Screen.CollectionPage) : Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostChangeAsync(string screenKey, string change, CancellationToken ct)
    {
        if (await Load(screenKey, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        if (change == "add")
        {
            var widget = Widgets.FirstOrDefault(w => w.Key == NewWidgetKey && Enabled(w) && w.ConfigurationType == typeof(EmptyWidgetConfiguration));
            if (widget is null || Input.Rows.Count >= 128) return BadRequest();
            Input.Rows.Add(new() { Id = Guid.NewGuid(), WidgetKey = widget.Key, RegionKey = Regions(widget.Key).First(), ConfigurationVersion = widget.ConfigurationVersion });
        }
        else
        {
            var parts = change.Split(':', 2);
            if (parts.Length != 2 || !int.TryParse(parts[1], out var i) || i < 0 || i >= Input.Rows.Count) return BadRequest();
            if (parts[0] == "remove") Input.Rows.RemoveAt(i);
            else if (parts[0] == "up" && i > 0) (Input.Rows[i - 1], Input.Rows[i]) = (Input.Rows[i], Input.Rows[i - 1]);
            else if (parts[0] == "down" && i + 1 < Input.Rows.Count) (Input.Rows[i + 1], Input.Rows[i]) = (Input.Rows[i], Input.Rows[i + 1]);
            else return BadRequest();
        }
        ModelState.Clear();
        return Page();
    }
    public async Task<IActionResult> OnPostResetAsync(string screenKey, CancellationToken ct)
    {
        if (await Load(screenKey, ct) is { } failure) return failure;
        if (!SameRole() || !ModelState.IsValid) return Page();
        try
        {
            var saved = await TryWriteAsync(async () => await layouts.SaveRoleOverride(screenKey, RoleKey, new(null, Input.AssignmentVersion), ct));
            return saved ? RedirectToPage(Screen.CollectionPage) : Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
