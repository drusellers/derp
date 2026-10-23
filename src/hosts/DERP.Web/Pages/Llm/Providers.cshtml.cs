using DERP.Llm;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Llm;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProvidersModel(LlmSettingsOperations settings, LlmApprovalOperations approvals, LlmStore store,
    IWebHostEnvironment environment, IConfiguration configuration, LlmHealthCheck health) : WritePageModel
{
    public string Scope => environment.EnvironmentName;
    public LlmSettingsSnapshot Current { get; private set; } = null!;
    public IReadOnlyList<ApprovalView> Approvals { get; private set; } = [];
    [BindProperty] public SaveLlmConnections Input { get; set; } = new();
    public LlmTestResult? TestResult { get; private set; }
    [TempData] public string? SavedMessage { get; set; }
    public string RuntimeEndpoint(string provider) => configuration[LlmOptions.Key(provider, "BaseUrl")] ?? LlmOptions.DefaultBaseUrl(provider);
    public bool RuntimeKeySet(string provider) => !string.IsNullOrEmpty(configuration[LlmOptions.Key(provider, "ApiKey")]);
    public static string Source(string? environment) => environment switch { null => "Built-in", "" => "Global", _ => environment };
    private async Task Load(CancellationToken ct)
    {
        await store.Require("ReadLlm", false, ct);
        Current = await settings.Read(Scope, ct); Approvals = await approvals.List(Scope, ct);
    }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            await Load(ct);
            Input = new() { ExpectedVersion = Current.Version, Providers = Current.Providers.Select(p => new LlmConnectionEdit { Provider = p.Provider, BaseUrl = p.BaseUrl.Value }).ToList() };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await store.Require("ManageLlm", true, ct);
            if (ModelState.IsValid && await TryWriteAsync(() => settings.SaveConnections(Scope, Input, ct)))
            { SavedMessage = "Connections saved. Endpoint changes invalidate previous approval bindings. No provider request was made."; return RedirectToPage(); }
            await Load(ct);
            foreach (var p in Input.Providers) p.ApiKey = null;
            foreach (var key in ModelState.Keys.Where(k => k.EndsWith(".ApiKey", StringComparison.OrdinalIgnoreCase)).ToArray()) ModelState.Remove(key);
            if (!Input.Providers.Select(p => p.Provider).SequenceEqual(LlmOptions.Providers))
            {
                Input.Providers = Current.Providers.Select(p => new LlmConnectionEdit { Provider = p.Provider, BaseUrl = p.BaseUrl.Value }).ToList();
                ModelState.Clear(); ModelState.AddModelError("", "Invalid provider list. Reload before saving.");
            }
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostTestAsync(Guid approvalId, Guid expectedApprovalVersion, string expectedConnectionVersion, CancellationToken ct)
    {
        try
        {
            ModelState.Clear();
            await TryWriteAsync(async () => TestResult = await approvals.Test(Scope, approvalId, expectedApprovalVersion, expectedConnectionVersion, health, ct));
            return await OnGetAsync(ct);
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}
