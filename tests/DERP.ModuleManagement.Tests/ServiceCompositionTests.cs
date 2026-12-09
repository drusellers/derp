using DERP.Abstractions;
using DERP.ApplicationComposition;
using DERP.Customers;
using DERP.GL;
using DERP.Inventory;
using DERP.Vendors;
using DERP.Warehouse;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.ModuleManagement.Tests;

public sealed class ServiceCompositionTests
{
    private const string OfflineConnection = "Host=127.0.0.1;Port=1;Database=not_connected;Username=none;Timeout=1";

    [Test]
    public async Task Shared_bootstrap_resolves_master_facades_without_database_work_or_host_dependencies()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentActor>(new Actor());
        services.AddSingleton<IOperationAuthorizer>(new Deny());
        services.AddSingleton(_ => NpgsqlDataSource.Create(OfflineConnection));
        services.AddDerpBusinessData(o => { o.ConnectionString = OfflineConnection; o.EnableRetryOnFailure = false; });
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var customers = scope.ServiceProvider.GetRequiredService<CustomerMasterOperations>();
        var vendors = scope.ServiceProvider.GetRequiredService<VendorMasterOperations>();
        var items = scope.ServiceProvider.GetRequiredService<ItemMasterOperations>();
        var warehouses = scope.ServiceProvider.GetRequiredService<WarehouseMasterOperations>();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountMasterOperations>();
        var journals = scope.ServiceProvider.GetRequiredService<JournalMaintenance>();
        var id = Guid.NewGuid();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await customers.Get(id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await vendors.Get(id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await items.Get(id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await warehouses.Get(id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await accounts.Get(id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await journals.Post(new(id)));
    }

    private sealed record Actor : ICurrentActor { public string ActorId => "composition-test"; }
    private sealed class Deny : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }
}
