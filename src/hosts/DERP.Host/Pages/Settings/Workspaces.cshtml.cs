using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WorkspacesModel(WorkspaceNavigationStore store, IOperationAuthorizer authorizer) : WritePageModel
{
    [TempData] public string? SavedMessage { get; set; }
    public WorkspaceNavigationSnapshot Snapshot { get; private set; } = null!;
    public bool CanManage { get; private set; }
    public static string Roles(WorkspaceDefinition workspace) => string.Join(", ", (workspace.RoleIds ?? []).Select(id => ErpRoles.Get(id).Name));
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            await Load(ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostReorderAsync(Guid? expectedVersion, Guid[] order, CancellationToken ct)
    {
        try
        {
            await Load(ct);
            if (!CanManage) return StatusCode(403);
            if (ModelState.IsValid && await TryWriteAsync(() => store.ReorderWorkspaces(expectedVersion, order, ct)))
            {
                SavedMessage = "Workspace order saved.";
                return RedirectToPage();
            }
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    private async Task Load(CancellationToken ct)
    {
        Snapshot = await store.Read(ct);
        CanManage = await authorizer.IsAllowed("ManageWorkspaceNavigation", Guid.Parse(WorkspaceNavigation.SingletonId), ct);
    }
}
