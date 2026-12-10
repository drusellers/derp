using DERP.Abstractions;
using DERP.ProcureToPay;
using DERP.Web.Operations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Finance;

public sealed class ReconciliationModel(WebBusinessOperations operations, IOperationAuthorizer authorizer, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? AsOf { get; set; }
    public string Title { get; private set; } = "";
    public decimal? Subledger { get; private set; }
    public decimal GeneralLedger { get; private set; }
    public decimal? Difference => Subledger - GeneralLedger;
    public ReceivingStatement? Receiving { get; private set; }

    public async Task<IActionResult> OnGetAsync(string kind, CancellationToken ct)
    {
        var permission = kind switch
        {
            "receivables" => "Reconcile",
            "payables" => "ReconcilePayables",
            "received-not-invoiced" => "ReconcileReceiving",
            _ => null
        };
        if (permission is null) return NotFound();
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) return StatusCode(403);
        Title = kind switch { "receivables" => "AR reconciliation", "payables" => "AP reconciliation", _ => "Received-not-invoiced reconciliation" };
        AsOf ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (!ModelState.IsValid) return Page();
        try
        {
            if (kind == "receivables")
            {
                var report = await (await operations.ReceivablesInquiry(ct)).Reconcile(AsOf.Value, ct);
                Subledger = report.Subledger;
                GeneralLedger = report.GeneralLedger;
            }
            else if (kind == "payables")
            {
                var report = await (await operations.Payables(true, ct)).Reconcile(AsOf.Value, ct);
                Subledger = report.Subledger;
                GeneralLedger = report.GeneralLedger;
            }
            else
            {
                var report = await (await operations.ReceivingInquiry(ct)).ReceivingInquiry(AsOf.Value, ct);
                Receiving = report.Statement;
                Subledger = report.Reconciliation.Subledger;
                GeneralLedger = report.Reconciliation.GeneralLedger;
            }
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        catch (PostingAccountSetupException)
        {
            ModelState.AddModelError("", "Configure the inquiry's control account in posting settings before reconciling.");
        }
        return Page();
    }
}
