using DERP.Abstractions;
using DERP.Configuration;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace DERP.DataLoader;

/// <summary>Atomic v1 setup loading. Public-key maps are batch-resolved once at the start of each attempt.</summary>
public sealed class DataLoader(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    internal IEnumerable<IInterceptor> Interceptors { get; init; } = [];

    public Task<LoadResult> PreviewAsync(string directory = "data", LoadOptions? options = null, CancellationToken ct = default) =>
        Execute(directory, options ?? new(), true, ct);
    public Task<LoadResult> LoadAsync(string directory = "data", LoadOptions? options = null, CancellationToken ct = default) =>
        Execute(directory, options ?? new(), false, ct);

    private async Task<LoadResult> Execute(string directory, LoadOptions options, bool preview, CancellationToken ct)
    {
        if (!Enum.IsDefined(options.Mode)) throw new ArgumentException("Unknown load mode.");
        var environment = ConfigurationKeys.NormalizeEnvironmentName(options.Environment);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength) throw new ArgumentException("Environment name is too long.");
        if (!preview && (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200))
            throw new ArgumentException("Loading requires an audit actor of 1–200 characters.");
        var data = await new DataDirectoryReader().ReadAsync(directory, ct);
        for (var attempt = 0; ; attempt++)
        {
            await using var session = await LoadSession.Open(source, clock, actor, preview, Interceptors, ct);
            try
            {
                var ledger = await session.Gl.Ledgers.AsNoTracking().SingleOrDefaultAsync(l => l.IsPrimary, ct)
                    ?? throw new InvalidOperationException("Initialize financial books explicitly before loading financial setup. Use Finance → Financial books or 'gl ledger initialize'. Company metadata in a data directory is not a ledger.");
                if (!await authorizer.IsAllowed("ReadLedger", ledger.Id, ct)) throw new UnauthorizedAccessException("Financial setup access denied.");
                var target = await TargetSnapshot.Read(session, data, environment, ct);
                var planner = new LoadPlanner(session, target, data, options, environment);
                var result = planner.Plan();
                if (preview) return result;
                foreach (var entry in session.Receivables.ChangeTracker.Entries<DERP.Receivables.CustomerFinancialSettings>()
                    .Where(e => e.State is EntityState.Added or EntityState.Modified))
                    if (!await authorizer.IsAllowed("SetCustomerFinancialSettings", entry.Entity.Id, ct))
                        throw new UnauthorizedAccessException("Customer financial setup denied.");
                foreach (var entry in session.Payables.ChangeTracker.Entries<DERP.Payables.VendorFinancialSettings>()
                    .Where(e => e.State is EntityState.Added or EntityState.Modified))
                    if (!await authorizer.IsAllowed("SetVendorFinancialSettings", entry.Entity.Id, ct))
                        throw new UnauthorizedAccessException("Vendor financial setup denied.");
                foreach (var entry in session.Warehouses.ChangeTracker.Entries()
                    .Where(e => e.Entity is DERP.Warehouse.WarehouseFacility or DERP.Warehouse.Bin && e.State is EntityState.Added or EntityState.Modified))
                    if (!await authorizer.IsAllowed("MaintainWarehouse", ((DERP.Data.Entity<Guid>)entry.Entity).Id, ct))
                        throw new UnauthorizedAccessException("Warehouse setup denied.");
                foreach (var file in data.Files)
                    switch (file.Type)
                    {
                        case "customers":
                            await session.Customers.SaveChangesAsync(ct);
                            await session.SaveCustomerSettings(ct); break;
                        case "vendors":
                            await session.Vendors.SaveChangesAsync(ct);
                            await session.SaveVendorSettings(ct); break;
                        case "items": await session.Items.SaveChangesAsync(ct); break;
                        case "warehouses": await session.Warehouses.SaveChangesAsync(ct); break;
                        case "accounts": await session.Gl.SaveChangesAsync(ct); break;
                        case "postingAccounts":
                            await new DerpConfigurationStore(session.Configuration).SetManyAsync(planner.ConfigurationWrites, ct); break;
                        case "supplierItems":
                            await new SupplierItemSetup(clock, actor, authorizer).SetInTransaction(session.Transaction, planner.SupplierWrites, ct); break;
                    }
                try { await session.Transaction.CommitAsync(ct); }
                catch (PostgresException) { throw; } // Server explicitly rejected commit; known rollback/retry semantics.
                catch (Exception ex) when (ex is NpgsqlException or OperationCanceledException or System.IO.IOException)
                { throw new DataLoadOutcomeUnknownException(ex); }
                return result with { Committed = true };
            }
            catch (Exception ex) when (!preview && attempt < 3 && Retryable(ex)) { /* dispose/rollback; re-resolve everything */ }
        }
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return ex is DbUpdateConcurrencyException;
    }
}
