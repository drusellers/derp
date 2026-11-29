using System.Data;
using DERP.Data;
using DERP.Inventory;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Stock;

internal sealed class StockSession : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction transaction;
    private readonly DbContext[] contexts;

    private StockSession(NpgsqlConnection connection, NpgsqlTransaction transaction, AuditingSaveChangesInterceptor audit)
    {
        this.connection = connection;
        this.transaction = transaction;
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>()
            .UseNpgsql(connection).AddInterceptors(audit).Options;
        Inventory = new(Options<InventoryDbContext>());
        Warehouses = new(Options<WarehouseDbContext>());
        Stock = new(Options<StockDbContext>());
        contexts = [Inventory, Warehouses, Stock];
    }

    internal InventoryDbContext Inventory { get; }
    internal WarehouseDbContext Warehouses { get; }
    internal StockDbContext Stock { get; }

    internal static async Task<StockSession> Open(NpgsqlDataSource source, AuditingSaveChangesInterceptor audit, CancellationToken ct)
    {
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            // Item-row locks serialize all quantity writers for an item. READ COMMITTED
            // ensures a waiter sees the predecessor's committed movements after taking the lock.
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            var session = new StockSession(connection, transaction, audit);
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
