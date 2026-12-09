using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace DERP.Web.Pages.Finance;
public abstract class FinancialInquiryModel(FinancialReports reports,TimeProvider clock,string kind) : PageModel
{
    public string Kind => kind;
    [BindProperty(SupportsGet=true)] public Guid LedgerId { get; set; }
    [BindProperty(SupportsGet=true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet=true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet=true)] public Guid? DimensionSetId { get; set; }
    [BindProperty(SupportsGet=true)] public Guid? AccountId { get; set; }
    [BindProperty(SupportsGet=true)] public string? FilterKind { get; set; }="all";
    [BindProperty(SupportsGet=true)] public int Offset { get; set; }
    public object? Report { get; private set; }
    public FinancialReportFilter Filter => new(LedgerId,From!.Value,To!.Value,DimensionSetId,AccountId,FilterKind??"all",100,Offset);
    public async Task<IActionResult> OnGetAsync(Guid? id,CancellationToken ct)
    {
        To??=DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime); From??=kind=="balance-sheet"?DateOnly.MinValue:new DateOnly(To.Value.Year,1,1);
        if(id is {} account) AccountId=account;
        if(!ModelState.IsValid) return BadRequest(ModelState);
        try
        {
            Report=kind switch
            {
                "income-statement"=>await reports.IncomeStatement(Filter,ct),
                "balance-sheet"=>await reports.BalanceSheet(Filter,ct),
                "general-ledger"=>await reports.GeneralLedger(Filter,ct),
                _=>await reports.AccountActivity(Filter,ct)
            }; return Page();
        }
        catch(KeyNotFoundException) { return NotFound(); }
        catch(ArgumentException e) { ModelState.AddModelError("",e.Message); Response.StatusCode=400; return Page(); }
        catch(InvalidOperationException e) { ModelState.AddModelError("",e.Message); return Page(); }
    }
    public string Detail(Guid? accountId,DateOnly from,DateOnly to,string? filterKind="all",int offset=0) =>
        "/finance/general-ledger?LedgerId="+LedgerId+"&From="+from.ToString("yyyy-MM-dd")+"&To="+to.ToString("yyyy-MM-dd")
        +"&DimensionSetId="+DimensionSetId+"&AccountId="+accountId+"&FilterKind="+filterKind+"&Offset="+offset;
}
public sealed class IncomeStatementModel(FinancialReports reports,TimeProvider clock) : FinancialInquiryModel(reports,clock,"income-statement");
public sealed class BalanceSheetModel(FinancialReports reports,TimeProvider clock) : FinancialInquiryModel(reports,clock,"balance-sheet");
public sealed class GeneralLedgerModel(FinancialReports reports,TimeProvider clock) : FinancialInquiryModel(reports,clock,"general-ledger");
public sealed class AccountActivityModel(FinancialReports reports,TimeProvider clock) : FinancialInquiryModel(reports,clock,"account-activity");
