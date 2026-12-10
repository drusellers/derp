using DERP.GL;
using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SalesPostingModel(SalesPostingSettingsOperations settings, IWebHostEnvironment environment,
    IConfiguration configuration) : WritePageModel
{
    public SalesPostingSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    [BindProperty] public SettingsInput Input { get; set; } = new();
    [BindProperty(Name = "Create")] public Dictionary<string, AccountCreationInput> Create { get; set; } = [];
    public AccountCreationInput Creation(string role) => Create.GetValueOrDefault(role) ?? new();
    [TempData] public string? SavedMessage { get; set; }
    public sealed class SettingsInput
    {
        public string ExpectedVersion { get; set; } = "";
        public string? Receivables { get; set; }
        public string? Revenue { get; set; }
        public string? Cash { get; set; }
        public string? ShippingRevenue { get; set; }
        public string? TaxPayable { get; set; }
    }

    public IEnumerable<SelectListItem> Accounts(AccountType type) => Current!.Accounts.Where(a => a.Type == type)
        .Select(a => new SelectListItem(a.Number + " · " + a.Name, a.Number));
    public string Runtime(string key) => string.IsNullOrEmpty(configuration[key]) ? "Not configured" : configuration[key]!;
    public static string Source(SalesPostingSetting setting) => setting.SourceEnvironment switch
    { null => "Not configured", "" => "Global", var name => name };

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            Input = new()
            {
                ExpectedVersion = Current.Version,
                Receivables = Current.Values["Sales:Accounts:Receivables"].Value,
                Revenue = Current.Values["Sales:Accounts:Revenue"].Value,
                Cash = Current.Values["Sales:Accounts:Cash"].Value,
                ShippingRevenue = Current.Values["Sales:Accounts:ShippingRevenue"].Value,
                TaxPayable = Current.Values["Sales:Accounts:TaxPayable"].Value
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
                new(Input.ExpectedVersion, Input.Receivables ?? "", Input.Revenue ?? "", Input.Cash ?? "", Input.ShippingRevenue, Input.TaxPayable, AccountCreationInput.Requests(Create, "Sales")), ct)))
            {
                SavedMessage = "Sales posting accounts saved. Allow up to 30 seconds for the running host to reload, then retry posting.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
