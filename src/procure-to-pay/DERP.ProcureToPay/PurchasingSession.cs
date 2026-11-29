using System.Data;
using DERP.Vendors;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Stock;
using DERP.Payables;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.ProcureToPay;

/// <summary>Owns fresh contexts sharing one connection and one transaction, including audit interceptors.</summary>
internal sealed class PurchasingSession : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction transaction;
    private readonly DbContext[] contexts;
    private bool ownsTransaction = true;

    private PurchasingSession(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit)
    {
        this.connection = connection;
        this.transaction = transaction;
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>()
            .UseNpgsql(connection).AddInterceptors(audit).Options;
        Vendors = new(Options<VendorsDbContext>());
        Inventory = new(Options<InventoryDbContext>());
        Purchasing = new(Options<PurchasingDbContext>());
        Payables = new(Options<PayablesDbContext>());
        Gl = new(Options<GlDbContext>());
        Warehouses = new(Options<WarehouseDbContext>());
        Stock = new(Options<StockDbContext>());
        Payables.Workflow = true;
        Purchasing.Receiving = true;
        Purchasing.Planning = true;
        contexts = [Vendors, Inventory, Warehouses, Stock, Purchasing, Payables, Gl];
    }

    internal VendorsDbContext Vendors { get; }
    internal InventoryDbContext Inventory { get; }
    internal PurchasingDbContext Purchasing { get; }
    internal PayablesDbContext Payables { get; }
    internal GlDbContext Gl { get; }
    internal WarehouseDbContext Warehouses { get; }
    internal StockDbContext Stock { get; }

    internal static async Task<PurchasingSession> Open(NpgsqlDataSource source, AuditingSaveChangesInterceptor audit, CancellationToken ct, bool receiving = false)
    {
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(receiving ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable, ct);
            var session = new PurchasingSession(connection, transaction, audit);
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

    internal static async Task<PurchasingSession> Attach(NpgsqlConnection connection, NpgsqlTransaction transaction,
        AuditingSaveChangesInterceptor audit, CancellationToken ct)
    {
        var session = new PurchasingSession(connection, transaction, audit) { ownsTransaction = false };
        try
        {
            foreach (var context in session.contexts) await context.Database.UseTransactionAsync(transaction, ct);
            return session;
        }
        catch { await session.DisposeAsync(); throw; }
    }

    internal Task Commit(CancellationToken ct) => transaction.CommitAsync(ct);

    public async ValueTask DisposeAsync()
    {
        foreach (var context in contexts) await context.DisposeAsync();
        if (ownsTransaction)
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
