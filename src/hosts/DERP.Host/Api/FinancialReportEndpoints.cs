using DERP.GL;
namespace DERP.Web.Api;
public static class FinancialReportEndpoints
{
    public static IEndpointRouteBuilder MapFinancialReports(this IEndpointRouteBuilder endpoints)
    {
        var api=endpoints.MapGroup("/api/fms/gl").WithTags("General Ledger"); api.AddEndpointFilter<OperationHttpFilter>();
        foreach(var kind in new[] { "trial-balance", "income-statement", "balance-sheet", "general-ledger", "account-activity" })
        {
            api.MapGet("/"+kind,async(Guid? ledgerId,DateOnly? from,DateOnly to,Guid? dimensionSetId,Guid? accountId,string? filterKind,int? limit,int? offset,FinancialReports reports,CancellationToken ct)=>
            {
                var filter=new FinancialReportFilter(ledgerId??Guid.Empty,from??DateOnly.MinValue,to,dimensionSetId,accountId,filterKind??"all",limit??100,offset??0);
                object result=kind switch
                {
                    "trial-balance"=>await reports.TrialBalance(filter,ct),
                    "income-statement"=>await reports.IncomeStatement(filter,ct),
                    "balance-sheet"=>await reports.BalanceSheet(filter,ct),
                    "general-ledger"=>await reports.GeneralLedger(filter,ct),
                    _=>await reports.AccountActivity(filter,ct)
                };
                return Results.Ok(ApiDocument<object>.Create(result));
            }).WithResource("gl.reports",kind,"read");
        }
        api.MapGet("/balances/reconciliation",async(Guid ledgerId,BalanceOperations balances,CancellationToken ct)=>Results.Ok(ApiDocument<object>.Create(await balances.Reconcile(ledgerId,ct)))).WithResource("gl.balances","reconcile","read");
        api.MapPost("/balances/rebuild",async(RebuildLedgerBalances request,BalanceOperations balances,CancellationToken ct)=>Results.Ok(ApiDocument<object>.Create(await balances.Rebuild(request,ct)))).WithResource("gl.balances","rebuild","write");
        return endpoints;
    }
}
