using System.ComponentModel.DataAnnotations;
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
    public IReadOnlyList<FreightService> LoadedServices
    {
        get
        {
            try { return FreightCatalog.Services(FreightCatalog.Parse(configuration[FreightCatalog.Key])); }
            catch (ArgumentException) { return []; } // Show no offerings, never invent a runtime fallback.
        }
    }
    [BindProperty] public string ExpectedVersion { get; set; } = "";
    [BindProperty] public Guid OriginLocationId { get; set; }
    [BindProperty] public string ServiceId { get; set; } = SimulatedFreightProvider.DefaultService;
    [BindProperty] public string CatalogDefaultService { get; set; } = SimulatedFreightProvider.DefaultService;
    [BindProperty] public List<CarrierInput> Carriers { get; set; } = [];
    [TempData] public string? SavedMessage { get; set; }
    public sealed class CarrierInput
    {
        [StringLength(50)] public string? Id { get; set; }
        [StringLength(100)] public string? Name { get; set; }
        public bool IsActive { get; set; } = true;
        public List<LevelInput> Levels { get; set; } = [];
    }
    public sealed class LevelInput
    {
        [StringLength(50)] public string? Id { get; set; }
        [StringLength(100)] public string? Name { get; set; }
        public bool IsActive { get; set; } = true;
        public int? CalendarDays { get; set; }
        public decimal? Amount { get; set; }
    }
    private void LoadCatalog()
    {
        CatalogDefaultService = Current!.Service.Value;
        Carriers = Current.Carriers.Select(c => new CarrierInput
        {
            Id = c.Id, Name = c.Name, IsActive = c.IsActive,
            Levels = c.Levels.Select(l => new LevelInput { Id = l.Id, Name = l.Name, IsActive = l.IsActive,
                CalendarDays = l.CalendarDays, Amount = l.Amount }).Append(new()).ToList()
        }).Append(new() { Levels = [new()] }).ToList();
    }
    private IReadOnlyList<FreightCarrier> BuildCatalog() => Carriers
        .Where(c => !string.IsNullOrWhiteSpace(c.Id) || !string.IsNullOrWhiteSpace(c.Name)
            || c.Levels.Any(l => !string.IsNullOrWhiteSpace(l.Id) || !string.IsNullOrWhiteSpace(l.Name) || l.Amount is not null || l.CalendarDays is not null))
        .Select(c => new FreightCarrier(c.Id?.Trim() ?? "", c.Name?.Trim() ?? "", c.Levels
            .Where(l => !string.IsNullOrWhiteSpace(l.Id) || !string.IsNullOrWhiteSpace(l.Name) || l.Amount is not null || l.CalendarDays is not null)
            .Select(l => new FreightServiceLevel(l.Id?.Trim() ?? "", l.Name?.Trim() ?? "", l.CalendarDays,
                l.Amount ?? throw new ArgumentException("Enter a charge for each service level, including zero."), l.IsActive)).ToArray(), c.IsActive)).ToArray();

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            ExpectedVersion = Current.Version;
            OriginLocationId = Guid.TryParse(Current.Origin.Value, out var id) ? id : Guid.Empty;
            ServiceId = Current.Service.Value;
            LoadCatalog();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Carriers[", StringComparison.Ordinal) || k == "CatalogDefaultService").ToArray()) ModelState.Remove(key);
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope,
                new(ExpectedVersion, OriginLocationId, ServiceId), ct)))
            {
                SavedMessage = "Freight defaults saved. Existing orders and receipts are unchanged.";
                return RedirectToPage();
            }
            Current = await settings.Read(Scope, ct);
            LoadCatalog();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostCatalogAsync(CancellationToken ct)
    {
        try
        {
            ModelState.Remove(nameof(OriginLocationId)); ModelState.Remove(nameof(ServiceId));
            if (ModelState.IsValid && await TryWriteAsync(() => settings.SaveCatalog(Scope,
                new(ExpectedVersion, BuildCatalog(), CatalogDefaultService), ct)))
            {
                SavedMessage = "Carriers, service levels and charges saved. Existing orders keep their saved freight; explicitly requote affected drafts.";
                return RedirectToPage(null, null, null, "carriers");
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
