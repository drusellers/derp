using System.Text.Json;
using DERP.Llm;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Llm;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ModelModel(LlmApprovalOperations approvals, LlmSettingsOperations settings, LlmStore store, IWebHostEnvironment environment) : WritePageModel
{
    [BindProperty] public SaveModelApproval Input { get; set; } = new();
    [BindProperty] public string? ManualEfforts { get; set; }
    public ApprovalView? Current { get; private set; }
    public CatalogModel? Catalog { get; private set; }
    public string Scope => environment.EnvironmentName;
    private async Task Load(Guid? id, CancellationToken ct)
    {
        await store.Require("ReadLlm", false, ct);
        if (id is not null) Current = (await approvals.List(Scope, ct)).SingleOrDefault(a => a.Approval.Id == id) ?? throw new KeyNotFoundException();
        if (!string.IsNullOrEmpty(Input.CatalogProviderId))
            Catalog = await store.Transaction(async (db, token) => await db.CatalogModels.AsNoTracking()
                .SingleOrDefaultAsync(m => m.ProviderId == Input.CatalogProviderId && m.ModelId == Input.ModelId, token), ct);
    }
    public async Task<IActionResult> OnGetAsync(Guid? id, string? catalogProviderId, string? modelId, string? provider, CancellationToken ct)
    {
        try
        {
            var connection = await settings.Read(Scope, ct);
            if (id is { })
            {
                Current = (await approvals.List(Scope, ct)).SingleOrDefault(a => a.Approval.Id == id);
                if (Current is null) return NotFound();
                var a = Current.Approval;
                Input = new() { Id = a.Id, ExpectedVersion = a.Version, Provider = a.Provider, ModelId = a.ModelId,
                    CatalogProviderId = a.CatalogProviderId, IsApproved = a.IsApproved, Overrides = JsonSerializer.Deserialize<ModelOverrides>(a.Overrides) ?? new() };
                ManualEfforts = Input.Overrides.Efforts is null ? null : string.Join(",", Input.Overrides.Efforts);
            }
            else Input = new() { Provider = LlmOptions.Providers.Contains(provider ?? "") ? provider! : "openai", CatalogProviderId = catalogProviderId, ModelId = modelId ?? "" };
            Input.ExpectedConnectionVersion = connection.Version;
            await Load(id, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public Task<IActionResult> OnPostAsync(Guid? id, CancellationToken ct) => Save(id, false, ct);
    public Task<IActionResult> OnPostResetAsync(Guid? id, CancellationToken ct) => Save(id, true, ct);
    private async Task<IActionResult> Save(Guid? id, bool reset, CancellationToken ct)
    {
        try
        {
            if (id != Input.Id) return BadRequest();
            Input.Overrides = reset ? new() : Input.Overrides with { Efforts = string.IsNullOrWhiteSpace(ManualEfforts) ? null : ManualEfforts.Split(',').Select(e => e.Trim()).ToArray() };
            if (ModelState.IsValid)
            {
                Guid saved = Guid.Empty;
                if (await TryWriteAsync(async () => saved = await approvals.Save(Scope, Input, ct))) return RedirectToPage(new { id = saved });
            }
            await Load(id, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}
