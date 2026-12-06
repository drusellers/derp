using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.GL;
using DERP.ProcureToPay;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.ProcureToPay.Invoices;

public sealed class NewModel(WebBusinessOperations processes, VendorsDbContext vendors, GlDbContext gl, TimeProvider clock,
    DERP.Abstractions.IOperationAuthorizer authorizer) : WritePageModel
{
    [BindProperty] public BillInput Input { get; set; } = new();
    public ExpenseBillOptions Choices { get; private set; } = new([], []);
    public sealed class BillInput
    {
        public Guid Id { get; set; }
        [Required, StringLength(50)] public string VendorNumber { get; set; } = "";
        [Required, StringLength(200)] public string VendorInvoiceNumber { get; set; } = "";
        public DateOnly Date { get; set; }
        public DateOnly? DueDate { get; set; }
        [StringLength(50)] public string? PaymentTermCode { get; set; }
        [MinLength(1), MaxLength(100)] public List<BillLineInput> Lines { get; set; } = [new()];
    }
    public sealed class BillLineInput
    {
        [Required, StringLength(50)] public string AccountNumber { get; set; } = "";
        [Required, StringLength(200)] public string Description { get; set; } = "";
        public decimal Amount { get; set; }
    }
    private async Task Load(CancellationToken ct) => Choices = await (await processes.Payables(false, ct)).ExpenseBillSetup(limit: 100, ct: ct);
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        Input.Id = Guid.NewGuid(); Input.Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        try { await Load(ct); return Page(); } catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAddLineAsync(CancellationToken ct)
    {
        if (Input.Lines.Count >= 100) ModelState.AddModelError("", "A bill supports at most 100 expense lines.");
        else Input.Lines.Add(new());
        try { await Load(ct); return Page(); } catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostRemoveLineAsync(CancellationToken ct)
    {
        if (Input.Lines.Count > 1)
        {
            var last = Input.Lines.Count - 1;
            Input.Lines.RemoveAt(last);
            foreach (var field in new[] { "AccountNumber", "Description", "Amount" }) ModelState.Remove($"Input.Lines[{last}].{field}");
        }
        try { await Load(ct); return Page(); } catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (!await authorizer.IsAllowed("PrepareExpenseBill", Guid.Empty, ct)
                || !await authorizer.IsAllowed("ReadVendor", Guid.Empty, ct)
                || !await authorizer.IsAllowed("ReadAccount", Guid.Empty, ct)) return StatusCode(403);
            if (ModelState.IsValid && await TryWriteAsync(async () =>
            {
                if (Input.Id == Guid.Empty) throw new ArgumentException("Reload the draft form to obtain a command identity.");
                var vendorNumber = Vendor.NormalizeNumber(Input.VendorNumber);
                var vendor = await vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Number == vendorNumber, ct)
                    ?? throw new ArgumentException("Vendor number was not found.");
                if (!await authorizer.IsAllowed("ReadVendor", vendor.Id, ct)) throw new UnauthorizedAccessException();
                var numbers = Input.Lines.Select(l => l.AccountNumber.Trim()).Distinct().ToArray();
                var accounts = await gl.Accounts.AsNoTracking().Where(a => numbers.Contains(a.Number)).ToDictionaryAsync(a => a.Number, ct);
                foreach (var account in accounts.Values)
                    if (!await authorizer.IsAllowed("ReadAccount", account.Id, ct)) throw new UnauthorizedAccessException();
                var lines = Input.Lines.Select(l => new ExpenseBillLine(
                    accounts.TryGetValue(l.AccountNumber.Trim(), out var account) ? account.Id : throw new ArgumentException("An expense account number was not found."),
                    l.Description, l.Amount)).ToArray();
                await (await processes.Payables(false, ct)).PrepareExpenseBill(Input.Id, vendor.Id, Input.VendorInvoiceNumber,
                    Input.Date, lines, Input.DueDate, string.IsNullOrWhiteSpace(Input.PaymentTermCode) ? null : Input.PaymentTermCode, ct);
            }))
                return RedirectToPage("./Details", new { id = Input.Id });
            await Load(ct); return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
