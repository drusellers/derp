using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FedExModel(FedExSettingsOperations settings, IWebHostEnvironment environment) : WritePageModel
{
    public string Scope => environment.EnvironmentName;
    public FedExSettingsSnapshot? Current { get; private set; }
    [BindProperty] public SaveFedExSettings Input { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }
    public static string Source(string? environment) => environment switch { null => "Not configured", "" => "Global", _ => environment };

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = new() { ExpectedVersion = Current.Version };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope, Input, ct)))
            {
                SavedMessage = "FedEx sandbox settings saved. No FedEx request was made.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            // Never echo submitted credentials, including on a stale or invalid save.
            Input.AccountNumber = Input.ApiKey = Input.ApiSecret = null;
            ModelState.Remove("Input.AccountNumber");
            ModelState.Remove("Input.ApiKey");
            ModelState.Remove("Input.ApiSecret");
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
