using System.Security.Cryptography;
using System.Text;
using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Edi.PurchaseOrders;

public sealed class X12Model(PurchaseOrderX12Preview preview) : PageModel
{
    public PurchaseOrderPreview Preview { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
    public string Fingerprint { get; private set; } = "";
    public string VendorLabel { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct, DateTimeOffset? at = null, bool download = false, string? fingerprint = null)
    {
        Response.Headers.CacheControl = "no-store";
        At = at ?? DateTimeOffset.UtcNow;
        Preview = (await preview.Read(id, ct, At))!;
        if (Preview is null) return NotFound();
        VendorLabel = Preview.VendorLabel;
        if (Preview.Text is not null)
            Fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(Preview.Text)));
        if (!download) return Page();
        if (Preview.Text is null) return BadRequest(Preview.Blocker ?? "The preview is unavailable.");
        if (fingerprint is not null && fingerprint != Fingerprint)
            return StatusCode(409, "The purchase order or partner setup changed. Reload the preview before downloading.");
        return File(Encoding.ASCII.GetBytes(Preview.Text), "text/plain", $"{id:D}.850.preview.x12");
    }
}
