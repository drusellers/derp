using System.Data;
using DERP.Customers;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Receivables;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.OrderToCash;

/// <summary>Owns fresh contexts sharing one connection and one transaction, including audit interceptors.</summary>
internal sealed class AccountingSession : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction transaction;
    private readonly DbContext[] contexts;

    private AccountingSession(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit)
    {
        this.connection = connection;
        this.transaction = transaction;
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).AddInterceptors(audit).Options;
        Customers = new(Options<CustomersDbContext>());
        Inventory = new(Options<InventoryDbContext>());
        Sales = new(Options<SalesDbContext>());
        Receivables = new(Options<ReceivablesDbContext>());
        Gl = new(Options<GlDbContext>());
        Stock = new(Options<StockDbContext>());
        Warehouses = new(Options<WarehouseDbContext>());
        Receivables.FundingWorkflow = true;
        Sales.Fulfillment = true;
        Sales.Charges = true;
        contexts = [Customers, Inventory, Warehouses, Stock, Sales, Receivables, Gl];
    }

    internal CustomersDbContext Customers { get; }
    internal InventoryDbContext Inventory { get; }
    internal SalesDbContext Sales { get; }
    internal ReceivablesDbContext Receivables { get; }
    internal GlDbContext Gl { get; }
    internal StockDbContext Stock { get; }
    internal WarehouseDbContext Warehouses { get; }

    internal static async Task<AccountingSession> Open(NpgsqlDataSource source, AuditingSaveChangesInterceptor audit, CancellationToken ct, bool shipping = false)
    {
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(shipping ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable, ct);
            var session = new AccountingSession(connection, transaction, audit);
            try
            {
                foreach (var context in session.contexts)
                    await context.Database.UseTransactionAsync(transaction, ct);
                return session;
            }
            catch { await session.DisposeAsync(); throw; }
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    internal Task Commit(CancellationToken ct) => transaction.CommitAsync(ct);

    public async ValueTask DisposeAsync()
    {
        foreach (var context in contexts) await context.DisposeAsync();
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }
}
