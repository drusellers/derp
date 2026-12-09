using System.CommandLine;
using DERP.GL;
using Npgsql;
namespace DERP.CLI;
public sealed partial class CliApp
{
    private Command FinancialInquiries()
    {
        var group=new Command("report","Authorized financial inquiries and rebuildable cache reconciliation.");
        foreach(var kind in new[] { "trial-balance","income-statement","balance-sheet","general-ledger","account-activity","reconcile","rebuild" })
        {
            var ledger=new Option<Guid>("--ledger"); var from=new Option<string?>("--from"); var to=new Option<string?>("--to");
            var set=new Option<Guid?>("--dimension-set"); var account=new Option<Guid?>("--account-id");
            var limit=new Option<int>("--limit") { DefaultValueFactory=_=>100 }; var offset=new Option<int>("--offset");
            var commandId=new Option<Guid>("--command-id"); var reason=new Option<string?>("--reason");
            var command=new Command(kind) { ledger,from,to,set,account,limit,offset,commandId,reason };
            BindHost(command,kind=="rebuild",async(connection,who,p,ct)=>
            {
                await using var source=NpgsqlDataSource.Create(connection); var access=new TrustedLocalWorkflowAuthorizer();
                var balances=new BalanceOperations(source,access,new CliActor(who),TimeProvider.System);
                if(kind=="reconcile") return new CommandResult(await balances.Reconcile(p.GetValue(ledger),ct));
                if(kind=="rebuild") return new CommandResult(await balances.Rebuild(new(p.GetValue(commandId),p.GetValue(ledger),p.GetValue(reason)??""),ct));
                var reports=new FinancialReports(source,access);
                var filter=new FinancialReportFilter(p.GetValue(ledger),p.GetValue(from) is {} start?Date(start):DateOnly.MinValue,
                    Date(p.GetValue(to)??throw new ArgumentException("--to is required.")),p.GetValue(set),p.GetValue(account),"all",p.GetValue(limit),p.GetValue(offset));
                return new CommandResult(kind switch
                {
                    "trial-balance"=>(object)await reports.TrialBalance(filter,ct),
                    "income-statement"=>await reports.IncomeStatement(filter,ct),
                    "balance-sheet"=>await reports.BalanceSheet(filter,ct),
                    "general-ledger"=>await reports.GeneralLedger(filter,ct),
                    _=>await reports.AccountActivity(filter,ct)
                });
            });
            group.Subcommands.Add(command);
        }
        return group;
    }
}
