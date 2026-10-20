using DERP.Email;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmailModel(EmailSettingsOperations settings, IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    public EmailSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    public string RuntimeProvider => configuration[EmailOptions.ProviderKey] ?? "null";
    public string? RuntimeDirectory => configuration[EmailOptions.DirectoryKey];
    [BindProperty] public SettingsInput Input { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }

    public sealed class SettingsInput
    {
        public string ExpectedVersion { get; set; } = "";
        public string Provider { get; set; } = "null";
        public string? Directory { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = new() { ExpectedVersion = Current.Version, Provider = Current.Provider.Value, Directory = Current.Directory.Value };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() =>
                settings.Save(Scope, new(Input.ExpectedVersion, Input.Provider, Input.Directory), ct)))
            {
                SavedMessage = "Email settings saved. Running hosts may need up to 30 seconds to reload.";
                return RedirectToPage();
            }
            // Retain submitted values AND the old version on validation/conflict. Never silently rebase a stale save.
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public static string Source(EmailSettingValue value) => value.SourceEnvironment switch
    {
        null => "Built-in default",
        "" => "Global",
        var name => name
    };
}
