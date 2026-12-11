using System.Text;
using DERP.EDI;
using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Edi;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Transaction)]
public sealed class DocumentModel(EdiDocumentOperations operations) : WritePageModel
{
    public EdiDocumentDetail Detail { get; private set; } = null!;
    public X12Document? Parsed { get; private set; }
    public string? OriginalText { get; private set; }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var detail = await operations.Get(id, ct);
        if (detail is null) return NotFound();
        Detail = detail;
        try
        {
            OriginalText = new UTF8Encoding(false, true).GetString(detail.Document.RawPayload);
            if (detail.Document.EnvelopeStatus == "Valid") Parsed = X12Codec.Read(OriginalText);
        }
        catch (Exception ex) when (ex is DecoderFallbackException or X12Exception) { }
        return Page();
    }
    public async Task<IActionResult> OnGetPayloadAsync(Guid id, CancellationToken ct)
    {
        var detail = await operations.Get(id, ct);
        return detail is null ? NotFound() : File(detail.Document.RawPayload, "application/octet-stream", "edi-original.x12");
    }
    public async Task<IActionResult> OnPostInspectAsync(Guid id, CancellationToken ct)
    {
        await operations.Inspect(id, ct);
        return RedirectToPage(new { id });
    }
}
