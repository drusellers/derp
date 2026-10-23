using DERP.Llm;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Llm.Profiles;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EditModel(LlmProfileOperations profiles, LlmApprovalOperations approvals, IWebHostEnvironment environment) : WritePageModel
{
    [BindProperty] public LlmProfileEdit Input { get; set; } = new();
    public IReadOnlyList<ApprovalView> Approvals { get; private set; } = [];
    public LlmResolution? Resolution { get; private set; }
    public string Scope => environment.EnvironmentName;
    private async Task<bool> Load(Guid? id, CancellationToken ct)
    {
        Approvals = await approvals.List(Scope, ct);
        if (id is { }) { var current = (await profiles.List(Scope, ct)).Profiles.SingleOrDefault(p => p.Profile.Id == id); if (current is null) return false; Resolution = current.Resolution; }
        return true;
    }
    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        try
        {
            if (!await Load(id, ct)) return NotFound();
            if (id is { })
            {
                var current = (await profiles.List(Scope, ct)).Profiles.Single(p => p.Profile.Id == id);
                Input = new() { Id = id, ExpectedVersion = current.Profile.Version, Name = current.Profile.Name, IsActive = current.Profile.IsActive,
                    Entries = current.Entries.OrderBy(e => e.Role == "systemone" ? 0 : 1).ThenBy(e => e.Alias).Select(e => new LlmEntryEdit { Alias = e.Alias, Role = e.Role, ApprovedModelId = e.ApprovedModelId, Effort = e.Effort }).ToList() };
            }
            else Input.Entries = [new() { Alias = "systemone", Role = "systemone" }];
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct)
    {
        try
        {
            if (id != Input.Id) return BadRequest();
            if (ModelState.IsValid)
            {
                Guid saved = Guid.Empty;
                if (await TryWriteAsync(async () => saved = await profiles.Save(Scope, Input, ct))) return RedirectToPage(new { id = saved });
            }
            if (!await Load(id, ct)) return NotFound();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
    public async Task<IActionResult> OnPostRowsAsync(Guid? id, string? removeAlias, CancellationToken ct)
    {
        try
        {
            if (id != Input.Id || Input.Entries.Count > 100) return BadRequest();
            if (removeAlias is null) Input.Entries.Add(new() { Alias = "specialist-" + (Input.Entries.Count + 1), Role = "systemtwo" });
            else Input.Entries.RemoveAll(e => e.Role == "systemtwo" && e.Alias == removeAlias);
            ModelState.Clear();
            if (!await Load(id, ct)) return NotFound();
            return Page(); // Form editing only; nothing persisted, even without JavaScript.
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
