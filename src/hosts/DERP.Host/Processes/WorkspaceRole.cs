using DERP.Abstractions;

namespace DERP.Web.Processes;

/// <summary>A browser workspace preference, never an identity or permission.</summary>
public static class WorkspaceRole
{
    public const string CookieName = "derp.workspace-role";
    public static ErpRole? Find(string? id) => ErpRoles.All.FirstOrDefault(r => r.Id == id);
    public static ErpRole Resolve(HttpRequest request) =>
        Find(request.Path.StartsWithSegments("/open-work") ? request.Query["role"].ToString() : null)
        ?? Find(request.Cookies[CookieName]) ?? ErpRoles.Get("sales");
}
