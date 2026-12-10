using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShipViaModel(FreightSettingsOperations settings, IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    public string Scope => environment.EnvironmentName;
    public FreightSettingsSnapshot Current { get; private set; } = null!;
    public string RuntimeDefault => configuration[ShipViaCatalog.DefaultKey] ?? ShipViaCatalog.DefaultId;
    [BindProperty] public string ExpectedVersion { get; set; } = "";
    [BindProperty] public string DefaultShipViaId { get; set; } = ShipViaCatalog.DefaultId;
    [BindProperty] public List<PolicyInput> Policies { get; set; } = [];
    [TempData] public string? SavedMessage { get; set; }
    public sealed class PolicyInput
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public int MaximumCalendarDays { get; set; } = 3;
        public string? AllowedServiceIds { get; set; }
        public bool IsActive { get; set; } = true;
    }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            ExpectedVersion = Current.Version;
            DefaultShipViaId = Current.DefaultShipVia.Value;
            try
            {
                Policies = ShipViaCatalog.Parse(Current.ShipVia.Value).Select(p => new PolicyInput
                {
                    Id = p.Id, Name = p.Name, MaximumCalendarDays = p.MaximumCalendarDays,
                    AllowedServiceIds = string.Join(", ", p.AllowedServiceIds), IsActive = p.IsActive
                }).ToList();
            }
            catch (ArgumentException ex) { ModelState.AddModelError("", ex.Message + " Enter a replacement catalog."); }
            Policies.Add(new());
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => settings.SaveShipVia(Scope,
                new(ExpectedVersion, Policies.Where(p => !string.IsNullOrWhiteSpace(p.Id) || !string.IsNullOrWhiteSpace(p.Name)
                    || !string.IsNullOrWhiteSpace(p.AllowedServiceIds)).Select(p => new ShipViaPolicy(p.Id?.Trim() ?? "", p.Name?.Trim() ?? "",
                        p.MaximumCalendarDays, (p.AllowedServiceIds ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), p.IsActive)).ToArray(),
                    DefaultShipViaId), ct)))
            {
                SavedMessage = "Ship Via saved. Existing orders and quotes are unchanged; requote affected drafts explicitly.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
