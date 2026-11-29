using System.ComponentModel.DataAnnotations;
using DERP.OrderToCash;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FreightDetailsModel(FreightSettingsOperations settings, IWebHostEnvironment environment, IConfiguration configuration) : WritePageModel
{
    [BindProperty(SupportsGet = true), FromRoute] public string Id { get; set; } = "";
    public bool IsDefaults => Id == "defaults";
    public bool IsRepair => Id == "repair";
    public string Title => IsDefaults ? "Delivery defaults" : IsRepair ? "Repair carrier catalog"
        : Id == "new" ? "New carrier" : Current?.Carriers.SingleOrDefault(c => c.Id == Id)?.Name ?? "Carrier";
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
    [BindProperty] public Guid OriginWarehouseId { get; set; }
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
        Carriers = Current.Carriers.Where(c => IsRepair || c.Id == Id).Select(c => new CarrierInput
        {
            Id = c.Id, Name = c.Name, IsActive = c.IsActive,
            Levels = c.Levels.Select(l => new LevelInput { Id = l.Id, Name = l.Name, IsActive = l.IsActive,
                CalendarDays = l.CalendarDays, Amount = l.Amount }).Append(new()).ToList()
        }).ToList();
        if (Id == "new" || IsRepair) Carriers.Add(new() { Levels = [new()] });
    }
    private IReadOnlyList<FreightCarrier> BuildCatalog() => Carriers
        .Where(c => !string.IsNullOrWhiteSpace(c.Id) || !string.IsNullOrWhiteSpace(c.Name)
            || c.Levels.Any(l => !string.IsNullOrWhiteSpace(l.Id) || !string.IsNullOrWhiteSpace(l.Name) || l.Amount is not null || l.CalendarDays is not null))
        .Select(c => new FreightCarrier(c.Id?.Trim() ?? "", c.Name?.Trim() ?? "", c.Levels
            .Where(l => !string.IsNullOrWhiteSpace(l.Id) || !string.IsNullOrWhiteSpace(l.Name) || l.Amount is not null || l.CalendarDays is not null)
            .Select(l => new FreightServiceLevel(l.Id?.Trim() ?? "", l.Name?.Trim() ?? "", l.CalendarDays,
                l.Amount ?? throw new ArgumentException("Enter a charge for each service level, including zero."), l.IsActive)).ToArray(), c.IsActive)).ToArray();

    private IReadOnlyList<FreightCarrier> MergeCatalog()
    {
        var edited = BuildCatalog();
        if (IsRepair) return edited;
        if (edited.Count != 1) throw new ArgumentException("Enter exactly one carrier.");
        if (Id == "new")
        {
            if (edited[0].Id is "defaults" or "repair" or "new")
                throw new ArgumentException("Choose a carrier ID other than defaults, repair or new.");
            return Current!.Carriers.Append(edited[0]).ToArray();
        }
        if (edited[0].Id != Id) throw new ArgumentException("Keep the existing carrier ID stable.");
        return Current!.Carriers.Select(c => c.Id == Id ? edited[0] : c).ToArray();
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            Current = await settings.Read(Scope, ct);
            if (!IsDefaults && !IsRepair && Id != "new" && !Current.Carriers.Any(c => c.Id == Id)) return NotFound();
            if (Current.CatalogError is not null && !IsRepair) return RedirectToPage(new { id = "repair" });
            ExpectedVersion = Current.Version;
            OriginWarehouseId = Guid.TryParse(Current.Origin.Value, out var id) ? id : Guid.Empty;
            ServiceId = Current.Service.Value;
            LoadCatalog();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!IsDefaults) return BadRequest();
        try
        {
            foreach (var key in ModelState.Keys.Where(k => k.StartsWith("Carriers[", StringComparison.Ordinal) || k == "CatalogDefaultService").ToArray()) ModelState.Remove(key);
            if (ModelState.IsValid && await TryWriteAsync(() => settings.Save(Scope,
                new(ExpectedVersion, OriginWarehouseId, ServiceId), ct)))
            {
                SavedMessage = "Freight defaults saved. Existing orders and receipts are unchanged.";
                return RedirectToPage("/Settings/Freight");
            }
            Current = await settings.Read(Scope, ct);
            LoadCatalog();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostCatalogAsync(CancellationToken ct)
    {
        if (IsDefaults) return BadRequest();
        try
        {
            Current = await settings.Read(Scope, ct);
            if (!IsRepair && Id != "new" && !Current.Carriers.Any(c => c.Id == Id)) return NotFound();
            if (Current.CatalogError is not null && !IsRepair) return RedirectToPage(new { id = "repair" });
            ModelState.Remove(nameof(OriginWarehouseId)); ModelState.Remove(nameof(ServiceId));
            if (ModelState.IsValid && await TryWriteAsync(() => settings.SaveCatalog(Scope,
                new(ExpectedVersion, MergeCatalog(), CatalogDefaultService), ct)))
            {
                SavedMessage = "Carriers, service levels and charges saved. Existing orders keep their saved freight; explicitly requote affected drafts.";
                return RedirectToPage("/Settings/Freight");
            }
            Current = await settings.Read(Scope, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
