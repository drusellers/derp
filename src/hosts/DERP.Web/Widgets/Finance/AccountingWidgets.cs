using DERP.Abstractions;
using DERP.GL;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Widgets.Finance;
public interface IFinancialWorkspaceContext { FinancialContext FinancialContext { get; } DateOnly AsOf { get; } }
public sealed record AccountingJournals(IReadOnlyList<JournalEntry> Journals);
public sealed record AccountingPeriods(IReadOnlyList<LedgerPeriod> Periods);
public sealed class AccountingBalancesWidget(FinancialReports reports) : IWidgetLoader<IFinancialWorkspaceContext,BalanceSheet>
{
    public static readonly WidgetDefinition Definition=WidgetDefinition.Create<IFinancialWorkspaceContext,BalanceSheet,AccountingBalancesWidget>(
        "gl.workspace-balances","Financial position","DERP.GL","/Views/Finance/Widgets/_Balances.cshtml","ReadFinancialReports",["summary","main"],c=>c.FinancialContext.LedgerId,usage:WidgetUsageDefinition.Display);
    public Task<BalanceSheet> LoadAsync(IFinancialWorkspaceContext c,CancellationToken ct)=>reports.BalanceSheet(new(c.FinancialContext.LedgerId,DateOnly.MinValue,c.AsOf),ct);
}
public sealed class AccountingJournalsWidget(GlDbContext db,IOperationAuthorizer authorizer) : IWidgetLoader<IFinancialWorkspaceContext,AccountingJournals>
{
    public static readonly WidgetDefinition Definition=WidgetDefinition.Create<IFinancialWorkspaceContext,AccountingJournals,AccountingJournalsWidget>(
        "gl.workspace-journals","Unposted journals","DERP.GL","/Views/Finance/Widgets/_Journals.cshtml","ReadJournal",["main"],c=>c.FinancialContext.LedgerId,usage:WidgetUsageDefinition.Display);
    public async Task<AccountingJournals> LoadAsync(IFinancialWorkspaceContext c,CancellationToken ct)
    {
        var rows=await db.JournalEntries.AsNoTracking().Where(j=>j.LedgerId==c.FinancialContext.LedgerId && j.AccountingDate<=c.AsOf && (j.Status==JournalEntryStatus.Draft || j.Status==JournalEntryStatus.Validated))
            .OrderBy(j=>j.AccountingDate).ThenBy(j=>j.Id).Take(10).ToListAsync(ct);
        foreach(var row in rows) if(!await authorizer.IsAllowed("ReadJournal",row.Id,ct)) throw new UnauthorizedAccessException("Journal access denied.");
        return new(rows);
    }
}
public sealed class AccountingPeriodsWidget(GlPeriodOperations periods) : IWidgetLoader<IFinancialWorkspaceContext,AccountingPeriods>
{
    public static readonly WidgetDefinition Definition=WidgetDefinition.Create<IFinancialWorkspaceContext,AccountingPeriods,AccountingPeriodsWidget>(
        "gl.workspace-periods","Fiscal period controls","DERP.GL","/Views/Finance/Widgets/_Periods.cshtml","ReadAccountingPeriods",["main"],_=>Guid.Empty,usage:WidgetUsageDefinition.Display);
    public async Task<AccountingPeriods> LoadAsync(IFinancialWorkspaceContext c,CancellationToken ct)=>new(await periods.List(c.AsOf.Year,ct));
}
public static class AccountingUiRegistration
{
    public const string Screen="gl.accounting.workspace";
    public static IServiceCollection AddAccountingWidgets(this IServiceCollection services)
    {
        services.AddSingleton(new ScreenDefinition(Screen,["summary","main"]));
        services.AddScoped<AccountingBalancesWidget>();services.AddScoped<AccountingJournalsWidget>();services.AddScoped<AccountingPeriodsWidget>();
        services.AddSingleton(AccountingBalancesWidget.Definition);services.AddSingleton(AccountingJournalsWidget.Definition);services.AddSingleton(AccountingPeriodsWidget.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(Screen,"summary",AccountingBalancesWidget.Definition.Key));
        services.AddSingleton(new DefaultWidgetPlacement(Screen,"main",AccountingJournalsWidget.Definition.Key,0));
        services.AddSingleton(new DefaultWidgetPlacement(Screen,"main",AccountingPeriodsWidget.Definition.Key,1));
        return services;
    }
}
