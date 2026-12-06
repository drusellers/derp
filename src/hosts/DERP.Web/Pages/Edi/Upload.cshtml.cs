using DERP.Web.Operations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.EDI;
using DERP.EdiIntegration;
using DERP.Web.Processes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.Pages.Edi;

[RequestSizeLimit(1_000_000)]
[RequestFormLimits(MultipartBodyLengthLimit = 1_000_000, ValueLengthLimit = 1_000_000)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UploadModel(PartnerOperations partners, Inbound850Operations imports,
    IDataProtectionProvider protection, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    private const int MaxBytes = 256_000;
    private IDataProtector Protector => protection.CreateProtector("EDI.Upload.Review.v1");
    private sealed record Review(Guid PartnerId, string Text, string Fingerprint, DateTimeOffset Expires);
    [BindProperty] public IFormFile? DocumentFile { get; set; }
    [BindProperty] public Guid? PartnerId { get; set; }
    [BindProperty] public string? ReviewToken { get; set; }
    public IReadOnlyList<SelectListItem> Partners { get; private set; } = [];
    public X12Document? Document { get; private set; }
    public string? CanonicalText { get; private set; }
    public Inbound850Preview? Preview { get; private set; }
    public string? ImportBlocker { get; private set; }

    private async Task Load(CancellationToken ct)
    {
        await partners.Require("ViewEdiDocument", Guid.Empty, ct);
        Partners = (await partners.List(ct)).Where(p => p.IsActive && p.CustomerId != null)
            .Select(p => new SelectListItem(p.Code + " · " + p.Name, p.Id.ToString())).ToArray();
    }
    public async Task OnGetAsync(CancellationToken ct) => await Load(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await Load(ct);
        ReviewToken = null;
        ModelState.Remove(nameof(ReviewToken));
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
            if (PartnerId is { } id && id != Guid.Empty)
            {
                try
                {
                    Preview = await imports.Preview(id, text, ct);
                    ReviewToken = Protector.Protect(JsonSerializer.Serialize(new Review(id, text,
                        Preview.ReviewFingerprint, clock.GetUtcNow().AddMinutes(30))));
                }
                catch (Exception ex) when (ex is ArgumentException or X12Exception) { ImportBlocker = ex.Message; }
            }
        });
        return Page();
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
    {
        await Load(ct);
        Guid orderId = Guid.Empty;
        var saved = await TryWriteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(ReviewToken) || ReviewToken.Length > 800_000)
                throw new ArgumentException("Upload and review a document before creating an order.");
            Review review;
            try { review = JsonSerializer.Deserialize<Review>(Protector.Unprotect(ReviewToken)) ?? throw new JsonException(); }
            catch (Exception ex) when (ex is CryptographicException or JsonException)
            { throw new ArgumentException("The review is invalid. Upload and review the document again."); }
            if (review.Expires < clock.GetUtcNow()) throw new ArgumentException("The review expired. Upload and review again.");
            try
            {
                orderId = await imports.Create(await processes.Sales(false, ct), review.PartnerId, review.Text, review.Fingerprint, ct);
            }
            catch (X12Exception ex) { throw new ArgumentException(ex.Message); }
        });
        return saved ? RedirectToPage("/OrderToCash/Orders/Details", new { id = orderId }) : Page();
    }
}
