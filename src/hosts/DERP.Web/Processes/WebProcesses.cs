using DERP.Abstractions;
using DERP.GL;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Processes;

/// <summary>Host composition only. Transaction and business rules remain in each process coordinator.</summary>
public sealed class WebProcesses(NpgsqlDataSource source, IConfiguration configuration, GlDbContext gl,
    TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public async Task<SalesAccounting> Sales(bool posting, CancellationToken ct)
    {
        var accounts = posting
            ? new AccountingAccounts(await Account("Sales:Accounts:Receivables", ct),
                await Account("Sales:Accounts:Revenue", ct), await Account("Sales:Accounts:Cash", ct))
            : new AccountingAccounts(Guid.Empty, Guid.Empty, Guid.Empty);
        return new(source, accounts, clock, actor, authorizer);
    }

    public async Task<PurchasingAccounting> Purchasing(bool posting, CancellationToken ct)
    {
        var accounts = posting
            ? new PurchasingAccounts(await Account("Purchasing:Accounts:Inventory", ct),
                await Account("Purchasing:Accounts:ReceivedNotInvoiced", ct),
                await Account("Purchasing:Accounts:Payables", ct), await Account("Purchasing:Accounts:Cash", ct))
            : new PurchasingAccounts(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);
        return new(source, accounts, clock, actor, authorizer);
    }

    private async Task<Guid> Account(string key, CancellationToken ct)
    {
        var number = configuration[key]?.Trim();
        if (string.IsNullOrWhiteSpace(number))
            throw new ArgumentException($"Configure {key} with a GL account number before posting.");
        return await gl.Accounts.AsNoTracking().Where(a => a.Number == number && a.IsActive)
            .Select(a => (Guid?)a.Id).SingleOrDefaultAsync(ct)
            ?? throw new ArgumentException($"Configured account {key} was not found or is inactive.");
    }
}
