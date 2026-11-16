using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class ImportModel(PartnerOperations operations, LegacyCatalog catalog) : WritePageModel
{
    public LegacyBatch? Batch { get; private set; }
    [BindProperty] public string Fingerprint { get; set; } = "";
    [TempData] public string? Confirmation { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await operations.Require("ImportEdiPartners", Guid.Empty, ct);
        Read();
        Fingerprint = Batch?.Fingerprint ?? "";
    }

    private void Read()
    {
        try { Batch = catalog.Read(); }
        catch (Exception ex) when (ex is ArgumentException or DERP.EDI.X12Exception)
        { ModelState.AddModelError("", ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { ModelState.AddModelError("", "The server could not read its local EDI catalog. Check storage access."); }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await operations.Require("ImportEdiPartners", Guid.Empty, ct);
        Read();
        if (!ModelState.IsValid) return Page();
        var count = 0;
        var saved = await TryWriteAsync(async () => count = await operations.Import(catalog, Fingerprint, ct));
        if (!saved) return Page();
        Confirmation = $"{count} local profiles imported. Assign vendors before previewing purchase orders. Source files were not changed.";
        return RedirectToPage("./Import");
    }
}
