using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RolesModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public sealed record RoleRow(ErpRole Role, WorkspaceDefinition Workspace, bool UsesFallback);

    public IReadOnlyList<RoleRow> Rows { get; private set; } = [];
    public string? Diagnostic { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var resolved = await navigation.Resolve();
        if (!resolved.All.Any(link => link.Destination.Id == "work-as-roles")) return StatusCode(403);

        var snapshot = resolved.Snapshot;
        Diagnostic = snapshot.Diagnostic;
        Rows = ErpRoles.All.Select(role =>
        {
            var workspace = WorkspaceNavigationResolver.Select(snapshot.Document, role.Id);
            return new RoleRow(role, workspace, workspace.RoleIds?.Contains(role.Id) != true);
        }).ToArray();
        return Page();
    }
}
