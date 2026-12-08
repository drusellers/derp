using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkspacesModel(WorkspaceNavigationStore store, IOperationAuthorizer authorizer) : PageModel
{
    public WorkspaceNavigationSnapshot Snapshot { get; private set; } = null!;
    public bool CanManage { get; private set; }
    public static string Roles(WorkspaceDefinition workspace) => string.Join(", ", (workspace.RoleIds ?? []).Select(id => ErpRoles.Get(id).Name));
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Snapshot = await store.Read(ct);
            CanManage = await authorizer.IsAllowed("ManageWorkspaceNavigation", Guid.Parse(WorkspaceNavigation.SingletonId), ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
