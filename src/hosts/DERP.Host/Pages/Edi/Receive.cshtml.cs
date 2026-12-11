using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Edi;

[RequestSizeLimit(1_000_000)]
[RequestFormLimits(MultipartBodyLengthLimit = 1_000_000)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class ReceiveModel(EdiDocumentOperations operations, PartnerOperations partners) : WritePageModel
{
    [BindProperty] public IFormFile? DocumentFile { get; set; }
    public async Task OnGetAsync(CancellationToken ct) => await partners.Require("ReceiveEdiDocument", Guid.Empty, ct);
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await partners.Require("ReceiveEdiDocument", Guid.Empty, ct);
        Guid id = default;
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            if (DocumentFile is null || DocumentFile.Length is < 1 or > EdiDocumentOperations.MaxPayloadBytes)
                throw new ArgumentException("Choose an X12 document up to 256 KB. Malformed documents are retained too.");
            await using var stream = DocumentFile.OpenReadStream();
            using var buffer = new MemoryStream();
            var bytes = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(bytes, ct)) > 0)
            {
                if (buffer.Length + read > EdiDocumentOperations.MaxPayloadBytes)
                    throw new ArgumentException("The document exceeds 256 KB.");
                await buffer.WriteAsync(bytes.AsMemory(0, read), ct);
            }
            id = await operations.Receive(buffer.ToArray(), "web-upload", DocumentFile.FileName, ct);
        })) return RedirectToPage("/Edi/Document", new { id });
        return Page();
    }
}
