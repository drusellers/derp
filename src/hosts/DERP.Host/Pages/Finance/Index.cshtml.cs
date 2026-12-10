using DERP.GL;
using DERP.Web.UserInterfaceManagement;
using DERP.Web.Widgets.Finance;
using Microsoft.AspNetCore.Mvc;
namespace DERP.Web.Pages.Finance;
[Screen(AccountingUiRegistration.Screen)]
public sealed class IndexModel(FinancialBooksOperations books,ScreenComposer composer,TimeProvider clock,BalanceOperations balances) : WritePageModel,IFinancialWorkspaceContext
{
    [BindProperty(SupportsGet=true)] public Guid? LedgerId { get; set; }
    [BindProperty(SupportsGet=true)] public DateOnly? Date { get; set; }
    public DateOnly AsOf=>Date??DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
    public FinancialContext FinancialContext { get; private set; }=null!;
    public bool StorageReady { get; private set; }=true;
    public FinancialBooksDetail? Books { get; private set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if(!ModelState.IsValid) return BadRequest();
        try
        {
            Books=await books.Get(ct); if(Books is null) return Page();
            if(LedgerId is {} id && id!=Books.Ledger.Id) return NotFound(); FinancialContext=Books.Context;
            var placements=new[] { new DefaultWidgetPlacement(AccountingUiRegistration.Screen,"summary",AccountingBalancesWidget.Definition.Key),
                new DefaultWidgetPlacement(AccountingUiRegistration.Screen,"main",AccountingJournalsWidget.Definition.Key,0),new DefaultWidgetPlacement(AccountingUiRegistration.Screen,"main",AccountingPeriodsWidget.Definition.Key,1) };
            var tab=ScreenTabDefinition.Create<IFinancialWorkspaceContext>(AccountingUiRegistration.Screen,"overview","General Accounting","ReadLedger",c=>c.FinancialContext.LedgerId,placements:placements);
            HttpContext.Features.Set(await composer.ComposeAsync(AccountingUiRegistration.Screen,this,ct,tab)); return Page();
        }
        catch(UnauthorizedAccessException) { return StatusCode(403); }
        catch(Npgsql.NpgsqlException) { StorageReady=false; return Page(); }
    }
    public async Task<IActionResult> OnPostRebuildAsync(Guid commandId,string reason,CancellationToken ct)
    {
        var current=await books.Get(ct)??throw new InvalidOperationException("Initialize financial books first.");
        if(ModelState.IsValid && await TryWriteAsync(async()=>await balances.Rebuild(new(commandId,current.Ledger.Id,reason),ct))) return RedirectToPage();
        return await OnGetAsync(ct);
    }
}
