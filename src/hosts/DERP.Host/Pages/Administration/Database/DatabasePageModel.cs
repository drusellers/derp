using DERP.DatabaseAdministration;
using DERP.UserInterfaceManagement;
using DERP.Web.Widgets.DatabaseAdministration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Administration.Database;

public abstract class DatabasePageModel(DatabaseWorkspaceServices services, DatabasePageDefinition definition) : PageModel
{
    protected DatabaseWorkspaceServices Services => services;
    public DatabasePageDefinition Definition => definition;
    public IReadOnlyList<DatabasePageDefinition> Navigation { get; private set; } = [];
    public DatabaseSample? Sample { get; private set; }
    public string? Unavailable { get; private set; }
    public string? MissingPermission { get; private set; }
    public bool StatementTextDenied { get; private set; }
    public bool HasMore { get; private set; }
    public bool CanShowText { get; private set; }
    public bool CanEditLayout { get; private set; }
    [BindProperty(SupportsGet = true)] public int Limit { get; set; } = 50;
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true)] public string? Schema { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncludeText { get; set; }

    public DatabasePanelArguments PanelArguments => new(
        definition.RouteIdentity is { } key ? RouteData.Values[key]?.ToString() : null,
        definition.Key == DatabaseScreens.Queries ? Sort : null, definition.Key == DatabaseScreens.Storage ? Schema : null,
        definition.Paged ? Limit : 50, definition.Paged ? Offset : 0, definition.Key == DatabaseScreens.Statement && IncludeText);

    protected abstract Task<(DatabaseSample Sample, bool More)> Load(CancellationToken ct);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!await services.Authorizer.IsAllowed(definition.Permission, Guid.Empty, ct)) return AccessDenied();
        var navigation = new List<DatabasePageDefinition>();
        foreach (var page in DatabaseScreens.All.Where(p => p.RouteIdentity is null))
            if (await services.Authorizer.IsAllowed(page.Permission, Guid.Empty, ct)) navigation.Add(page);
        Navigation = navigation.AsReadOnly();
        CanShowText = definition.Key == DatabaseScreens.Statement && services.QueryTextEnabled &&
            await services.Authorizer.IsAllowed(DatabasePermissions.QueryText, Guid.Empty, ct);
        CanEditLayout = definition.Key == DatabaseScreens.Overview &&
            await services.Authorizer.IsAllowed("ManageScreenLayouts", Guid.Empty, ct) &&
            await services.Authorizer.IsAllowed("ReadScreenLayouts", Guid.Empty, ct);

        if (!ModelState.IsValid) return BadRequest();
        try
        {
            // Load detail identity even when a saved layout hides its widget. The widget reuses the scoped authorized DTO.
            (Sample, HasMore) = await Load(ct);
            HttpContext.Features.Set(await services.Composer.ComposeAsync(definition.Key, this, ct));
            return Page();
        }
        catch (DatabaseUnavailableException failure)
        {
            Unavailable = failure.Code;
            Response.StatusCode = 503;
            return Page();
        }
        catch (UnauthorizedAccessException) { return AccessDenied(PanelArguments.IncludeText && !CanShowText); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ArgumentException) { return BadRequest(); }
    }

    private PageResult AccessDenied(bool statementText = false)
    {
        StatementTextDenied = statementText;
        MissingPermission = statementText ? DatabasePermissions.QueryText : definition.Permission;
        Response.StatusCode = 403;
        return Page();
    }
}

public abstract class DatabasePage<T>(DatabaseWorkspaceServices services, DatabasePanelDefinition<T> panel)
    : DatabasePageModel(services, panel.Page), IDatabasePanel<T> where T : class
{
    protected override async Task<(DatabaseSample, bool)> Load(CancellationToken ct)
    {
        var value = await Services.Load(panel, PanelArguments, ct);
        return (panel.Sample(value), panel.HasMore?.Invoke(value) == true);
    }
}
