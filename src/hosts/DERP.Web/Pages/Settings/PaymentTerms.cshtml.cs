using System.ComponentModel.DataAnnotations;
using DERP.PaymentTerms;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Settings;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PaymentTermsModel(PaymentTermOperations terms) : WritePageModel
{
    public IReadOnlyList<PaymentTerm> Terms { get; private set; } = [];
    [BindProperty] public TermInput Input { get; set; } = new();
    [TempData(Key = "PaymentTerms.Confirmation")] public string? Confirmation { get; set; }
    public sealed class TermInput
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        [Required, StringLength(50)] public string Code { get; set; } = "";
        [Required, StringLength(200)] public string Description { get; set; } = "";
        public PaymentTermKind Kind { get; set; } = PaymentTermKind.NetDays;
        [Range(0, 3650)] public int Days { get; set; } = 30;
    }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { Terms = await terms.List(ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            Terms = await terms.List(ct);
            if (ModelState.IsValid && await TryWriteAsync(async () =>
            {
                if (!Request.Form.ContainsKey("Input.Id")) throw new ArgumentException("Reload the new payment-term form.");
                var saved = await terms.Create(new(Input.Id, Input.Code, Input.Description, Input.Kind, Input.Days), ct);
                Confirmation = $"Payment term {saved.Code} created. Customer/vendor defaults and existing documents were not changed.";
            })) return RedirectToPage();
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
