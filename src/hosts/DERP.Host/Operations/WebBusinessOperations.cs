using DERP.Abstractions;
using DERP.GL;
using DERP.OrderToCash;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Operations;

/// <summary>Host composition only. Business operations own transactions and rules, independently of guided processes.</summary>
public sealed class WebBusinessOperations(NpgsqlDataSource source, IConfiguration configuration, GlDbContext gl,
    TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer, DERP.Tax.ITaxProvider taxProvider, IFreightProvider freightProvider,
    DERP.Abstractions.Events.IEventPublisherFactory eventPublishers)
{
    public async Task<DERP.WarehouseManagement.WarehouseExecutionOperations> Warehouse(CancellationToken ct) =>
        new(source, actor, clock, authorizer, await Sales(false, ct), eventPublishers);

    public async Task<SalesAccounting> Sales(bool posting, CancellationToken ct)
    {
        var accounts = posting
            ? new AccountingAccounts(await Account("Sales:Accounts:Receivables", ct),
                await Account("Sales:Accounts:Revenue", ct), await Account("Sales:Accounts:Cash", ct),
                await OptionalAccount("Sales:Accounts:TaxPayable", ct), await OptionalAccount("Sales:Accounts:ShippingRevenue", ct))
            : new AccountingAccounts(Guid.Empty, Guid.Empty, Guid.Empty);
        return new(source, accounts, clock, actor, authorizer, taxProvider, freightProvider,
            () => FreightCatalog.Parse(configuration[FreightCatalog.Key]),
            () => ShipViaCatalog.Parse(configuration[ShipViaCatalog.Key]), eventPublishers);
    }

    public async Task<PurchasingAccounting> Purchasing(bool posting, CancellationToken ct)
    {
        var accounts = posting
            ? new PurchasingAccounts(await Account("Purchasing:Accounts:Inventory", ct),
                await Account("Purchasing:Accounts:ReceivedNotInvoiced", ct),
                await Account("Purchasing:Accounts:Payables", ct), await Account("Purchasing:Accounts:Cash", ct),
                await OptionalAccount("Purchasing:Accounts:FreightExpense", ct), await OptionalAccount("Purchasing:Accounts:PurchaseTaxExpense", ct))
            : new PurchasingAccounts(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);
        return new(source, accounts, clock, actor, authorizer, eventPublishers);
    }

    public async Task<PurchasingAccounting> Payables(bool posting, CancellationToken ct, bool cash = false)
    {
        var accounts = posting
            ? new PurchasingAccounts(Guid.Empty, Guid.Empty, await Account("Purchasing:Accounts:Payables", ct),
                cash ? await Account("Purchasing:Accounts:Cash", ct) : Guid.Empty)
            : new PurchasingAccounts(Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);
        return new(source, accounts, clock, actor, authorizer, eventPublishers);
    }

    public async Task<SalesAccounting> ReceivablesInquiry(CancellationToken ct) =>
        new(source, new AccountingAccounts(await Account("Sales:Accounts:Receivables", ct), Guid.Empty, Guid.Empty),
            clock, actor, authorizer);

    public async Task<PurchasingAccounting> ReceivingInquiry(CancellationToken ct) =>
        new(source, new PurchasingAccounts(Guid.Empty, await Account("Purchasing:Accounts:ReceivedNotInvoiced", ct), Guid.Empty, Guid.Empty),
            clock, actor, authorizer, eventPublishers);

    private static ArgumentException AccountFailure(string key, string message) =>
        key.StartsWith("Sales:Accounts:", StringComparison.Ordinal) || key.StartsWith("Purchasing:Accounts:", StringComparison.Ordinal)
            ? new PostingAccountSetupException(key, message)
            : new ArgumentException(message);

    private Task<Guid> OptionalAccount(string key, CancellationToken ct) => string.IsNullOrWhiteSpace(configuration[key]) ? Task.FromResult(Guid.Empty) : Account(key, ct);

    private async Task<Guid> Account(string key, CancellationToken ct)
    {
        var number = configuration[key]?.Trim();
        if (string.IsNullOrWhiteSpace(number))
            throw AccountFailure(key, $"Configure {key} with a GL account number before posting.");
        return await gl.Accounts.AsNoTracking().Where(a => a.Number == number && a.IsActive)
            .Select(a => (Guid?)a.Id).SingleOrDefaultAsync(ct)
            ?? throw AccountFailure(key, $"Configured account {key} was not found or is inactive.");
    }
}
