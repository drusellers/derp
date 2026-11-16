using DERP.GL;
using DERP.ProcureToPay;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchaseInvoicesModel(PurchaseInvoiceChargesSettingsOperations settings,
    IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    public PurchaseInvoiceChargesSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    [BindProperty] public SettingsInput Input { get; set; } = new();
    [BindProperty(Name = "Create")] public Dictionary<string, AccountCreationInput> Create { get; set; } = [];
    public AccountCreationInput Creation(string role) => Create.GetValueOrDefault(role) ?? new();
    [TempData] public string? SavedMessage { get; set; }
    public sealed class SettingsInput
    {
        public string ExpectedVersion { get; set; } = "";
        public string? FreightExpense { get; set; }
        public string? PurchaseTaxExpense { get; set; }
    }
    public IEnumerable<SelectListItem> Accounts => Current!.Accounts.Where(a => a.Type == AccountType.Expense)
        .Select(a => new SelectListItem(a.Number + " · " + a.Name, a.Number));
    public string Runtime(string key) => string.IsNullOrWhiteSpace(configuration[key]) ? "Not configured" : configuration[key]!;
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = new() { ExpectedVersion = Current.Version,
                FreightExpense = Current.Values["Purchasing:Accounts:FreightExpense"].Value,
                PurchaseTaxExpense = Current.Values["Purchasing:Accounts:PurchaseTaxExpense"].Value };
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope,
                new(Input.ExpectedVersion, Input.FreightExpense ?? "", Input.PurchaseTaxExpense ?? "", AccountCreationInput.Requests(Create, "Purchasing")), ct)))
            {
                SavedMessage = "Purchase invoice settings saved. Allow up to 30 seconds for the host to reload before posting.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
