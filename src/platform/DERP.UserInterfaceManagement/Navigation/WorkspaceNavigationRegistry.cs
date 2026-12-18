using DERP.UserInterfaceManagement;

namespace DERP.UserInterfaceManagement;

public sealed class WorkspaceNavigationRegistry(NavigationRegistry catalog) : IWorkspaceNavigationRegistry
{
    public static Guid StarterForRole(string roleId) => Guid.Parse(roleId switch
    {
        "purchasing" or "payables" => "22222222-2222-4222-8222-222222222222",
        "planning" or "warehouse" => "33333333-3333-4333-8333-333333333333",
        "accounting" => "44444444-4444-4444-8444-444444444444",
        "setup" or DERP.Abstractions.ErpRoles.AdministratorId => "55555555-5555-4555-8555-555555555555",
        _ => "11111111-1111-4111-8111-111111111111"
    });
    public bool Contains(string destinationId) => destinationId is not ("overview" or "open-work" or "all-pages" or "settings" or "documentation" or "processes") && catalog.Find(destinationId) is not null;
    public WorkspaceDocument Defaults => new(1, Array.AsReadOnly(catalog.Starters.Select(w =>
        new WorkspaceDefinition(w.Id, w.Name, true, Array.AsReadOnly(w.Groups.Select(g => new WorkspaceGroup(g.Name, g.Destinations)).ToArray()),
            Array.AsReadOnly(DERP.Abstractions.ErpRoles.All.Where(r => StarterForRole(r.Id) == w.Id).Select(r => r.Id).ToArray()))).ToArray()));
}
