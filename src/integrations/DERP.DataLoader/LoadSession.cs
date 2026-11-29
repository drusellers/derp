using System.Data;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.Data;
using DERP.GL;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Purchasing;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.DataLoader;

internal sealed class LoadSession : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    public NpgsqlTransaction Transaction { get; }
    public CustomersDbContext Customers { get; }
    public VendorsDbContext Vendors { get; }
    public InventoryDbContext Items { get; }
    public WarehouseDbContext Warehouses { get; }
    public GlDbContext Gl { get; }
    public ConfigurationDbContext Configuration { get; }
    public PurchasingDbContext Purchasing { get; }
    public DERP.Receivables.ReceivablesDbContext Receivables { get; }
    public DERP.Payables.PayablesDbContext Payables { get; }
    private readonly DbContext[] contexts;

    private LoadSession(NpgsqlConnection connection, NpgsqlTransaction transaction, TimeProvider clock,
        ICurrentActor actor, IEnumerable<IInterceptor> interceptors)
    {
        this.connection = connection; Transaction = transaction;
        var audit = new AuditingSaveChangesInterceptor(clock, actor);
        DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>()
            .UseNpgsql(connection, pg => pg.UseParadeDb()).AddInterceptors(interceptors.Append(audit)).Options;
        Customers = new(Options<CustomersDbContext>()); Vendors = new(Options<VendorsDbContext>());
        Items = new(Options<InventoryDbContext>()); Warehouses = new(Options<WarehouseDbContext>());
        Gl = new(Options<GlDbContext>()); Configuration = new(Options<ConfigurationDbContext>());
        Purchasing = new(Options<PurchasingDbContext>());
        Receivables = new(Options<DERP.Receivables.ReceivablesDbContext>());
        Payables = new(Options<DERP.Payables.PayablesDbContext>());
        contexts = [Customers, Vendors, Items, Warehouses, Gl, Configuration, Purchasing, Receivables, Payables];
    }
    public static async Task<LoadSession> Open(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
        bool preview, IEnumerable<IInterceptor> interceptors, CancellationToken ct)
    {
        var connection = await source.OpenConnectionAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(preview ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
            var session = new LoadSession(connection, transaction, clock, actor, interceptors);
            try
            {
                foreach (var db in session.contexts) await db.Database.UseTransactionAsync(transaction, ct);
                if (preview) await session.Gl.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
                return session;
            }
            catch { await session.DisposeAsync(); throw; }
        }
        catch { await connection.DisposeAsync(); throw; }
    }
    // Master INSERT triggers create PREPAY defaults in the same transaction. Reconcile
    // planned new overrides in one batch, retaining the default row's audit/version.
    public async Task SaveCustomerSettings(CancellationToken ct)
    {
        var additions = Receivables.ChangeTracker.Entries<DERP.Receivables.CustomerFinancialSettings>()
            .Where(e => e.State == EntityState.Added).ToArray();
        var ids = additions.Select(e => e.Entity.Id).ToArray();
        var defaults = await Receivables.FinancialSettings.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var entry in additions)
            if (defaults.TryGetValue(entry.Entity.Id, out var existing))
            {
                var desired = entry.Entity;
                entry.State = EntityState.Detached;
                Receivables.Attach(existing);
                if (existing.DefaultTermId != desired.DefaultTermId || existing.CreditLimit != desired.CreditLimit)
                    existing.Change(desired.DefaultTermId, desired.CreditLimit);
            }
        await Receivables.SaveChangesAsync(ct);
    }
    public async Task SaveVendorSettings(CancellationToken ct)
    {
        var additions = Payables.ChangeTracker.Entries<DERP.Payables.VendorFinancialSettings>()
            .Where(e => e.State == EntityState.Added).ToArray();
        var ids = additions.Select(e => e.Entity.Id).ToArray();
        var defaults = await Payables.FinancialSettings.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var entry in additions)
            if (defaults.TryGetValue(entry.Entity.Id, out var existing))
            {
                var desired = entry.Entity;
                entry.State = EntityState.Detached;
                Payables.Attach(existing);
                if (existing.DefaultTermId != desired.DefaultTermId || existing.CreditLimit != desired.CreditLimit)
                    existing.Change(desired.DefaultTermId, desired.CreditLimit);
            }
        await Payables.SaveChangesAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in contexts) await db.DisposeAsync();
        await Transaction.DisposeAsync();
        await connection.DisposeAsync();
    }
}

/// <summary>One batched target snapshot per attempt. No per-record database lookups during planning.</summary>
internal sealed record TargetSnapshot(RecordResolver<Customer> Customers, RecordResolver<Vendor> Vendors,
    RecordResolver<Item> Items, RecordResolver<WarehouseFacility> Warehouses, RecordResolver<Account> Accounts,
    IReadOnlyDictionary<(Guid Vendor, Guid Item), SupplierItem> Suppliers, IReadOnlyList<ConfigurationEntry> Configuration)
{
    public IReadOnlyDictionary<string, DERP.PaymentTerms.PaymentTerm> Terms { get; init; } = new Dictionary<string, DERP.PaymentTerms.PaymentTerm>();
    public IReadOnlyDictionary<Guid, DERP.Receivables.CustomerFinancialSettings> CustomerSettings { get; init; } = new Dictionary<Guid, DERP.Receivables.CustomerFinancialSettings>();
    public IReadOnlyDictionary<Guid, DERP.Payables.VendorFinancialSettings> VendorSettings { get; init; } = new Dictionary<Guid, DERP.Payables.VendorFinancialSettings>();

    public static async Task<TargetSnapshot> Read(LoadSession s, DataSet data, string environment, CancellationToken ct)
    {
        var keys = data.PostingAccounts.Select(p => ConfigurationKeys.NormalizeKey(p.Key)).ToArray();
        var config = await s.Configuration.ConfigurationEntries.IgnoreQueryFilters()
            .Where(c => keys.Contains(c.NormalizedKey) && (c.EnvironmentName == environment || c.EnvironmentName == ""))
            .ToListAsync(ct);
        var customerKeys = data.Customers.Select(c => c.Number).ToArray();
        var vendorKeys = data.Vendors.Select(c => c.Number).ToArray();
        var itemKeys = data.Items.Select(c => c.Number).ToArray();
        var locationKeys = data.Warehouses.Select(c => c.Code).ToArray();
        var accountKeys = data.Accounts.Select(c => c.Number).Concat(config.Select(c => c.Value)).Distinct().ToArray();
        var customers = await s.Customers.Customers.Where(c => customerKeys.Contains(c.Number)).ToListAsync(ct);
        var vendors = await s.Vendors.Vendors.Where(c => vendorKeys.Contains(c.Number)).ToListAsync(ct);
        var items = await s.Items.Items.Where(c => itemKeys.Contains(c.Number)).ToListAsync(ct);
        var warehouses = await s.Warehouses.Warehouses.Include(w => w.Bins).Where(c => locationKeys.Contains(c.Code)).ToListAsync(ct);
        var accounts = await s.Gl.Accounts.Where(c => accountKeys.Contains(c.Number)).ToListAsync(ct);
        var vendorIds = vendors.Select(v => v.Id).ToArray();
        var itemIds = items.Select(i => i.Id).ToArray();
        var suppliers = await s.Purchasing.SupplierItems.AsNoTracking()
            .Where(l => vendorIds.Contains(l.VendorId) && itemIds.Contains(l.ItemId)).ToListAsync(ct);
        return new(new(customers, c => c.Number), new(vendors, v => v.Number), new(items, i => i.Number),
            new(warehouses, l => l.Code), new(accounts, a => a.Number),
            suppliers.ToDictionary(l => (l.VendorId, l.ItemId)), config)
        {
            Terms = await s.Receivables.Set<DERP.PaymentTerms.PaymentTerm>().AsNoTracking().ToDictionaryAsync(t => t.Code, ct),
            CustomerSettings = await s.Receivables.FinancialSettings.Where(p => customers.Select(c => c.Id).Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct),
            VendorSettings = await s.Payables.FinancialSettings.Where(p => vendorIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct)
        };
    }
}
