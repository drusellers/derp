using DERP.GL;
using DERP.ProcureToPay;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchasePostingModel(PurchasePostingSettingsOperations settings, IWebHostEnvironment environment,
    IConfiguration configuration) : WritePageModel
{
    public PurchasePostingSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    [BindProperty] public SettingsInput Input { get; set; } = new();
    [BindProperty(Name = "Create")] public Dictionary<string, AccountCreationInput> Create { get; set; } = [];
    public AccountCreationInput Creation(string role) => Create.GetValueOrDefault(role) ?? new();
    [TempData] public string? SavedMessage { get; set; }
    public sealed class SettingsInput
    {
        public string ExpectedVersion { get; set; } = "";
        public string? Inventory { get; set; }
        public string? ReceivedNotInvoiced { get; set; }
        public string? Cash { get; set; }
        public string? Payables { get; set; }
    }

    public IEnumerable<SelectListItem> Accounts(AccountType type) => Current!.Accounts.Where(a => a.Type == type)
        .Select(a => new SelectListItem(a.Number + " · " + a.Name, a.Number));
    public string Runtime(string key) => string.IsNullOrEmpty(configuration[key]) ? "Not configured" : configuration[key]!;
    public static string Source(PurchasePostingSetting setting) => setting.SourceEnvironment switch
    { null => "Not configured", "" => "Global", var name => name };

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = new()
            {
                ExpectedVersion = Current.Version,
                Inventory = Current.Values["Purchasing:Accounts:Inventory"].Value,
                ReceivedNotInvoiced = Current.Values["Purchasing:Accounts:ReceivedNotInvoiced"].Value,
                Cash = Current.Values["Purchasing:Accounts:Cash"].Value,
                Payables = Current.Values["Purchasing:Accounts:Payables"].Value
            };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope,
                new(Input.ExpectedVersion, Input.Inventory ?? "", Input.ReceivedNotInvoiced ?? "", Input.Payables ?? "", Input.Cash ?? "", AccountCreationInput.Requests(Create, "Purchasing")), ct)))
            {
                SavedMessage = "Purchasing posting accounts saved. Allow up to 30 seconds for the running host to reload, then retry posting.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
