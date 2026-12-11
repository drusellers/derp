using DERP.EdiIntegration;
using DERP.Web.Operations;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Edi;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Transaction)]
public sealed class TransactionModel(EdiDocumentOperations operations, EdiProcessingOperations processing,
    WebBusinessOperations business, PartnerOperations partners) : WritePageModel
{
    public EdiTransactionDetail Detail { get; private set; } = null!;
    public EdiProcessingPreview? Preview { get; private set; }
    public string? PartnerLabel { get; private set; }
    public string? ProcessingCode { get; private set; }
    [BindProperty] public string? ReviewFingerprint { get; set; }
    [BindProperty] public bool Confirmed { get; set; }
    [TempData] public string? Confirmation { get; set; }
    public bool CanPreview { get; private set; }
    public bool CanProcess { get; private set; }
    public bool CanMaintainReferences { get; private set; }
    public bool CanResolvePartner { get; private set; }
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> PartnerOptions { get; private set; } = [];
    [BindProperty] public Guid SelectedPartnerId { get; set; }
    [BindProperty] public bool ConfirmPartner { get; set; }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        var detail = await operations.GetTransaction(id, ct);
        if (detail is null) return false;
        Detail = detail;
        PartnerLabel = null;
        if (detail.Transaction.PartnerId is { } partnerId && await Allowed("ReadEdiPartner", partnerId, ct)
            && await partners.Get(partnerId, ct) is { } partner)
            PartnerLabel = partner.Code + " · " + partner.Name;
        CanPreview = await Allowed("PreviewEdiTransaction", id, ct);
        CanProcess = await Allowed("ProcessEdiTransaction", id, ct);
        CanMaintainReferences = detail.Transaction.PartnerId is { } referencePartner && await Allowed("MaintainEdiReferences", referencePartner, ct);
        CanResolvePartner = detail.Transaction.PartnerId is null && await Allowed("ResolveEdiTransaction", id, ct)
            && await Allowed("ListEdiPartners", Guid.Empty, ct);
        if (CanResolvePartner)
            PartnerOptions = (await partners.List(ct)).Where(p => p.IsActive && p.CustomerId is not null)
                .Select(p => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(p.Code + " · " + p.Name, p.Id.ToString())).ToArray();
        return true;
    }

    private async Task<bool> Allowed(string operation, Guid id, CancellationToken ct)
    {
        try { await partners.Require(operation, id, ct); return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private Task<bool> TryEdiWrite(Func<Task> action) => TryWriteAsync(async () =>
    {
        try { await action(); }
        catch (EdiProcessingException ex) { ProcessingCode = ex.Code; throw; }
    });

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct) => await Load(id, ct) ? Page() : NotFound();

    public async Task<IActionResult> OnPostPreviewAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        await TryEdiWrite(async () =>
        {
            Preview = await processing.Preview(id, ct);
            ReviewFingerprint = Preview.ReviewFingerprint;
            Confirmed = false;
        });
        // Never render a stale bound token after computing a new review.
        ModelState.Remove(nameof(ReviewFingerprint)); ModelState.Remove(nameof(Confirmed));
        await Load(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostResolvePartnerAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        if (await TryEdiWrite(async () => await processing.ResolvePartner(id, SelectedPartnerId, ConfirmPartner, ct)))
            return RedirectToPage(new { id });
        await Load(id, ct); return Page();
    }

    public async Task<IActionResult> OnPostProcessAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        if (await TryEdiWrite(async () =>
        {
            var result = await processing.Process(await business.Sales(false, ct), id, new(ReviewFingerprint ?? "", Confirmed), ct);
            Confirmation = result.Duplicate ? "Associated the existing sales order. It was not changed." : "Draft sales order created. Review delivery and billing before submitting it.";
        })) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
}
