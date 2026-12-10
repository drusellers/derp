using System.Text;
using DERP.EDI;
using DERP.EdiIntegration;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Edi;

[RequestSizeLimit(1_000_000)]
[RequestFormLimits(MultipartBodyLengthLimit = 1_000_000, ValueLengthLimit = 1_000_000)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UploadModel(PartnerOperations partners) : WritePageModel
{
    private const int MaxBytes = 256_000;
    [BindProperty] public IFormFile? DocumentFile { get; set; }
    public X12Document? Document { get; private set; }
    public string? CanonicalText { get; private set; }

    private async Task Load(CancellationToken ct) =>
        await partners.Require("ViewEdiDocument", Guid.Empty, ct);

    public async Task OnGetAsync(CancellationToken ct) => await Load(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await Load(ct);
        if (!ModelState.IsValid) return Page();
        await TryWriteAsync(async () =>
        {
            if (DocumentFile is null || DocumentFile.Length is < 1 or > MaxBytes)
                throw new ArgumentException("Choose a local X12 text file up to 256 KB.");
            await using var stream = DocumentFile.OpenReadStream();
            using var buffer = new MemoryStream();
            var bytes = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(bytes, ct)) > 0)
            {
                if (buffer.Length + read > MaxBytes) throw new ArgumentException("The file exceeds 256 KB.");
                await buffer.WriteAsync(bytes.AsMemory(0, read), ct);
            }
            string text;
            try { text = new UTF8Encoding(false, true).GetString(buffer.ToArray()); }
            catch (DecoderFallbackException) { throw new ArgumentException("Upload a UTF-8 or ASCII X12 text document, not a binary file."); }
            try
            {
                var document = X12Codec.Read(text);
                if (document.Segments.Count > 5000)
                    throw new ArgumentException("The viewer supports at most 5,000 segments per file.");
                Document = document;
                CanonicalText = X12Codec.Write(document);
            }
            catch (X12Exception ex) { throw new ArgumentException(ex.Message); }
        });
        return Page();
    }
}
