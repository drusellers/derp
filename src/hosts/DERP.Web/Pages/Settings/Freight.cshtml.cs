using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FreightModel(FreightSettingsOperations settings, IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    public FreightSettingsSnapshot? Current { get; private set; }
    public string Scope => environment.EnvironmentName;
    public string RuntimeOrigin => configuration[FreightOptions.OriginKey] ?? "Not configured";
    public string RuntimeService => configuration[FreightOptions.ServiceKey] ?? SimulatedFreightProvider.DefaultService;
    [BindProperty] public string ExpectedVersion { get; set; } = "";
    [BindProperty] public Guid OriginLocationId { get; set; }
    [BindProperty] public string ServiceId { get; set; } = SimulatedFreightProvider.DefaultService;
    [TempData] public string? SavedMessage { get; set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            ExpectedVersion = Current.Version;
            OriginLocationId = Guid.TryParse(Current.Origin.Value, out var id) ? id : Guid.Empty;
            ServiceId = Current.Service.Value;
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope,
                new(ExpectedVersion, OriginLocationId, ServiceId), ct)))
            {
                SavedMessage = "Freight defaults saved. Review draft orders explicitly; existing receipts are unchanged.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
