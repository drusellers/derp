using DERP.Abstractions;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestFormLimits(ValueCountLimit = 1000)]
public sealed class WorkspaceDetailModel(WorkspaceNavigationStore store, NavigationRegistry catalog, IOperationAuthorizer authorizer) : WritePageModel
{
    [BindProperty] public WorkspaceInput Input { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }
    public string RouteId { get; private set; } = "new";
    public bool IsNew => RouteId == "new";
    public bool CanManage { get; private set; }
    public WorkspaceNavigationSnapshot Snapshot { get; private set; } = null!;
    public IReadOnlyList<NavigationDestination> Destinations => catalog.All.Where(d => d.Id is not ("overview" or "open-work" or "all-pages" or "settings" or "processes")).ToArray();
    public string Label(string id) => catalog.Find(id)?.Label ?? $"Unknown destination: {id} — remove before saving";
    public string? Binding(string roleId) => Snapshot.Document.Workspaces.FirstOrDefault(w => w.Id != Input.Id && w.RoleIds?.Contains(roleId) == true)?.Name;
    public sealed class WorkspaceInput
    {
        public Guid Id { get; set; }
        public Guid? ExpectedVersion { get; set; }
        public string Name { get; set; } = "";
        public bool Active { get; set; } = true;
        public int Position { get; set; } = 1;
        public List<string> RoleIds { get; set; } = [];
        public List<GroupInput> Groups { get; set; } = [];
        public WorkspaceDefinition Definition() => new(Id, Name, Active,
            Groups.Select(g => new WorkspaceGroup(g.Name, g.Destinations.ToArray())).ToArray(), RoleIds.ToArray());
    }
    public sealed class GroupInput
    {
        public string Name { get; set; } = "";
        public List<string> Destinations { get; set; } = [];
        public string? AddDestination { get; set; }
    }
    private async Task<bool> Read(string id, CancellationToken ct)
    {
        RouteId = id;
        Snapshot = await store.Read(ct);
        CanManage = await authorizer.IsAllowed("ManageWorkspaceNavigation", Guid.Parse(WorkspaceNavigation.SingletonId), ct);
        return id == "new" || Guid.TryParse(id, out var key) && Snapshot.Document.Workspaces.Any(w => w.Id == key);
    }
    private bool MatchesRoute() => IsNew
        ? Input.Id != Guid.Empty && !Snapshot.Document.Workspaces.Any(w => w.Id == Input.Id)
        : Guid.TryParse(RouteId, out var id) && Input.Id == id;
    public async Task<IActionResult> OnGetAsync(string id, CancellationToken ct)
    {
        try
        {
            if (!await Read(id, ct)) return NotFound();
            if (IsNew)
            {
                if (!CanManage) return StatusCode(403);
                Input = new() { Id = Guid.NewGuid(), ExpectedVersion = Snapshot.Version, Position = Snapshot.Document.Workspaces.Count + 1 };
            }
            else
            {
                var workspace = Snapshot.Document.Workspaces.Single(w => w.Id == Guid.Parse(id));
                Input = new() { Id = workspace.Id, Name = workspace.Name, Active = workspace.Active, ExpectedVersion = Snapshot.Version,
                    Position = Snapshot.Document.Workspaces.ToList().FindIndex(w => w.Id == workspace.Id) + 1,
                    RoleIds = (workspace.RoleIds ?? []).ToList(), Groups = workspace.Groups.Select(g => new GroupInput
                    { Name = g.Name, Destinations = g.Destinations.ToList() }).ToList() };
            }
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostSaveAsync(string id, CancellationToken ct)
    {
        try
        {
            if (!await Read(id, ct)) return NotFound();
            if (!CanManage) return StatusCode(403);
            if (!MatchesRoute()) return BadRequest();
            if (ModelState.IsValid && await TryWriteAsync(() => store.SaveWorkspace(Input.ExpectedVersion, Input.Definition(), Input.Position, IsNew, ct)))
            {
                SavedMessage = "Workspace and role bindings saved. Other browsers see the change on their next request.";
                return RedirectToPage(new { id = Input.Id });
            }
            return Page(); // Preserve the posted workspace and original aggregate revision after conflicts.
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostDraftAsync(string id, string? command, CancellationToken ct)
    {
        try
        {
            if (!await Read(id, ct)) return NotFound();
            if (!CanManage) return StatusCode(403);
            if (!MatchesRoute()) return BadRequest();
            if (!ModelState.IsValid) return Page();
            if (!await TryWriteAsync(() => { ApplyDraft(command); return Task.CompletedTask; })) return Page();
            ModelState.Clear();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private void ApplyDraft(string? command)
    {
        if (Input.Groups.Count > 12 || Input.Groups.Sum(g => g.Destinations.Count) > 64) throw new ArgumentException("The workspace draft exceeds its limits.");
        var parts = (command ?? "").Split(':');
        if (parts[0] == "add-group")
        {
            if (Input.Groups.Count >= 12) throw new ArgumentException("Use at most 12 groups.");
            Input.Groups.Add(new() { Name = "New group " + (Input.Groups.Count + 1) }); return;
        }
        int Index(int part, int count)
        {
            if (parts.Length <= part || !int.TryParse(parts[part], out var index) || index < 0 || index >= count) throw new ArgumentException("Invalid draft action. Reload the editor.");
            return index;
        }
        void Move<T>(List<T> list, int index, int delta)
        {
            var next = index + delta;
            if (next < 0 || next >= list.Count) throw new ArgumentException("This entry is already at the edge.");
            (list[index], list[next]) = (list[next], list[index]);
        }
        var gi = Index(1, Input.Groups.Count); var group = Input.Groups[gi];
        switch (parts[0])
        {
            case "group-up": Move(Input.Groups, gi, -1); return;
            case "group-down": Move(Input.Groups, gi, 1); return;
            case "remove-group": Input.Groups.RemoveAt(gi); return;
            case "add-link":
                var target = group.AddDestination;
                if (target is null || !Destinations.Any(d => d.Id == target)) throw new ArgumentException("Choose a workspace destination.");
                if (Input.Groups.Sum(g => g.Destinations.Count) >= 64) throw new ArgumentException("Use at most 64 destinations per workspace.");
                if (Input.Groups.Any(g => g.Destinations.Contains(target))) throw new ArgumentException("That destination already appears in this workspace.");
                group.Destinations.Add(target); group.AddDestination = null; return;
        }
        var li = Index(2, group.Destinations.Count);
        switch (parts[0])
        {
            case "link-up": Move(group.Destinations, li, -1); return;
            case "link-down": Move(group.Destinations, li, 1); return;
            case "remove-link": group.Destinations.RemoveAt(li); return;
            default: throw new ArgumentException("Unknown draft action.");
        }
    }
}
