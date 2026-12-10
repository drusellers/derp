using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Vendors;
public sealed class FinancialSettingsModel(DERP.Vendors.VendorsDbContext parties,
    DERP.Payables.PayablesDbContext financial, WebBusinessOperations processes) : WritePageModel
{
    [BindProperty] public SettingsInput Input { get; set; } = new();
    public string PartyName { get; private set; } = "";
    public IReadOnlyList<DERP.PaymentTerms.PaymentTerm> Terms { get; private set; } = [];
    public sealed class SettingsInput
    {
        [Required, StringLength(50)] public string TermCode { get; set; } = "PREPAY";
        public decimal CreditLimit { get; set; }
        public Guid? Version { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        var workflow = await processes.Purchasing(false, ct);
        var settings = await workflow.GetVendorFinancialSettings(id, ct);
        Input = new() { TermCode = Terms.Single(t => t.Id == (settings?.DefaultTermId ?? DERP.PaymentTerms.PaymentTerm.PrepayId)).Code,
            CreditLimit = settings?.CreditLimit ?? 0, Version = settings?.Version };
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            var workflow = await processes.Purchasing(false, ct);
            await workflow.SetVendorFinancialSettings(id, Input.TermCode, Input.CreditLimit, Input.Version, ct);
        });
        return saved ? RedirectToPage(new { id }) : Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        var party = await parties.Vendors.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (party is null) return false;
        PartyName = party.Name;
        Terms = await financial.Set<DERP.PaymentTerms.PaymentTerm>().AsNoTracking().OrderBy(t => t.Code).ToListAsync(ct);
        return true;
    }
}
