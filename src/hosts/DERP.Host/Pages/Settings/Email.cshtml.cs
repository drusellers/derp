using DERP.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DERP.Web.Pages.Settings;

[EnableRateLimiting("email-test")]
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
        [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
        public SmtpOptions Smtp { get; set; } = new();
        public bool ClearPassword { get; set; }
    }

    [BindProperty] public string? TestRecipient { get; set; }

    public async Task<IActionResult> OnPostTestAsync(CancellationToken ct)
    {
        try
        {
            if (await TryWriteAsync(async () =>
            {
                try { await settings.SendTest(Scope, Input.ExpectedVersion, TestRecipient ?? "", configuration, ct); }
                catch (EmailDeliveryException ex) { throw new InvalidOperationException(ex.Message); }
            }))
            {
                SavedMessage = "SMTP server accepted the test email. This does not guarantee inbox delivery.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            Input = From(Current);
            ModelState.Remove("Input.Smtp.Password");
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    private static SettingsInput From(EmailSettingsSnapshot current) => new()
    {
        ExpectedVersion = current.Version, Provider = current.Provider.Value, Directory = current.Directory.Value, Smtp = current.Smtp
    };

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = From(Current);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() =>
                settings.Save(Scope, new(Input.ExpectedVersion, Input.Provider, Input.Directory, Input.Smtp, Input.ClearPassword), ct)))
            {
                SavedMessage = "Email settings saved. Running hosts may need up to 30 seconds to reload.";
                return RedirectToPage();
            }
            // Retain submitted values AND the old version on validation/conflict. Never silently rebase a stale save.
            Input.Smtp.Password = "";
            ModelState.Remove("Input.Smtp.Password");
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
