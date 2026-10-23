using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DERP.EDI;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class EditModel(TradingPartnerFileStore store) : PageModel
{
    public Guid? Id { get; private set; }
    public TradingPartnerEnrollment? Current { get; private set; }
    [BindProperty] public PartnerInput Input { get; set; } = new();
    [TempData] public string? SavedMessage { get; set; }

    public sealed class PartnerInput
    {
        public Guid NewId { get; set; }
        public Guid Version { get; set; }
        [Required, StringLength(50)] public string Code { get; set; } = "";
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [Required, StringLength(2, MinimumLength = 2)] public string LocalQualifier { get; set; } = "ZZ";
        [Required, StringLength(15)] public string LocalInterchangeId { get; set; } = "";
        [Required, StringLength(15, MinimumLength = 2)] public string LocalApplicationId { get; set; } = "";
        [Required, StringLength(2, MinimumLength = 2)] public string RemoteQualifier { get; set; } = "ZZ";
        [Required, StringLength(15)] public string RemoteInterchangeId { get; set; } = "";
        [Required, StringLength(15, MinimumLength = 2)] public string RemoteApplicationId { get; set; } = "";
        [Required, RegularExpression("[0-9]{5}")] public string InterchangeVersion { get; set; } = "00501";
        [Required, StringLength(30)] public string GroupVersion { get; set; } = "005010";
        [Required, RegularExpression("T|P|I")] public string UsageIndicator { get; set; } = "T";
        [Required, StringLength(1000)] public string TransactionSets { get; set; } = "";
        public bool IsActive { get; set; } = true;
    }

    public IActionResult OnGet(Guid? id)
    {
        Id = id;
        if (id is null) { Input.NewId = Guid.NewGuid(); return Page(); }
        Current = store.List().SingleOrDefault(x => x.Partner.Id == id);
        if (Current is null) return NotFound();
        var p = Current.Partner;
        Input = new()
        {
            Version = Current.Version, Code = p.Code, Name = p.Name, IsActive = Current.IsActive,
            LocalQualifier = p.Local.Qualifier, LocalInterchangeId = p.Local.InterchangeId, LocalApplicationId = p.Local.ApplicationId,
            RemoteQualifier = p.Remote.Qualifier, RemoteInterchangeId = p.Remote.InterchangeId, RemoteApplicationId = p.Remote.ApplicationId,
            InterchangeVersion = p.InterchangeVersion, GroupVersion = p.GroupVersion, UsageIndicator = p.UsageIndicator,
            TransactionSets = string.Join(", ", p.TransactionSets)
        };
        return Page();
    }

    public IActionResult OnPost(Guid? id)
    {
        Id = id;
        Current = id is null ? null : store.List().SingleOrDefault(x => x.Partner.Id == id);
        if (id is not null && Current is null) return NotFound();
        if (!ModelState.IsValid) return Page();
        try
        {
            var partner = new TradingPartner
            {
                Id = id ?? Input.NewId, Code = Input.Code.Trim(), Name = Input.Name.Trim(),
                Local = new() { Qualifier = Input.LocalQualifier, InterchangeId = Input.LocalInterchangeId, ApplicationId = Input.LocalApplicationId },
                Remote = new() { Qualifier = Input.RemoteQualifier, InterchangeId = Input.RemoteInterchangeId, ApplicationId = Input.RemoteApplicationId },
                InterchangeVersion = Input.InterchangeVersion, GroupVersion = Input.GroupVersion,
                UsageIndicator = Input.UsageIndicator,
                TransactionSets = Input.TransactionSets.Split([',', ' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList()
            };
            store.Save(partner, Input.Version, Input.IsActive, "web-dev");
            Serilog.Log.Information("EDI offline partner profile {PartnerId} saved by {Actor}", partner.Id, "web-dev");
            SavedMessage = "Partner profile saved. No connection or ERP processing was activated.";
            return RedirectToPage("./Edit", new { id = partner.Id });
        }
        catch (Exception ex) when (ex is X12Exception or ArgumentException or InvalidOperationException)
        {
            ModelState.AddModelError("", ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Warning(ex, "Could not save EDI partner profile");
            ModelState.AddModelError("", "The server could not save the profile. It may be busy or lack file access. Retry or ask the administrator to check the EDI storage directory.");
        }
        return Page();
    }

    public IActionResult OnGetExport(Guid id)
    {
        var row = store.List().SingleOrDefault(x => x.Partner.Id == id);
        if (row is null) return NotFound();
        if (!row.IsActive) return BadRequest("Activate this offline profile before exporting it.");
        return File(JsonSerializer.SerializeToUtf8Bytes(row.Partner, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }),
            "application/json", $"{id:D}.partner.json");
    }
}
