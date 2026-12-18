using DERP.Configuration;
using DERP.Customers;
using DERP.Data;
using DERP.DatabaseAdministration;
using DERP.GL;
using DERP.Inventory;
using DERP.Payables;
using DERP.Purchasing;
using DERP.Receivables;
using DERP.Sales;
using DERP.Stock;
using DERP.Vendors;
using DERP.Warehouse;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.ApplicationComposition;

/// <summary>Shared, explicit module bootstrap. Hosts supply identity, authorization, connection and optional adapters.</summary>
public static class ApplicationServiceRegistration
{
    public static IServiceCollection AddDerpApplicationServices(this IServiceCollection services)
    {
        services.AddDerpDataCore();
        services.AddDatabaseAdministration();
        var modules = DerpModules.CreateRegistry();
        services.TryAddSingleton(modules);
        DERP.Scheduling.JobServiceRegistration.AddDerpScheduling(services, new DERP.Scheduling.JobRegistry(modules.All));
        services.TryAddScoped<DERP.Abstractions.Scheduling.IJobCompanyBinding, LocalJobCompanyBinding>();
        services.TryAddScoped<DERP.ModuleManagement.ModuleQueries>();
        services.TryAddSingleton(new DERP.RuntimeManagement.RuntimeHeartbeatOptions());
        services.TryAddScoped<DERP.RuntimeManagement.RuntimeQueries>();
        services.TryAddScoped<DERP.RuntimeManagement.RuntimeHeartbeat>();
        DERP.EventManagement.EventServiceRegistration.AddDerpEventManagement(services,
            new DERP.EventManagement.EventRegistry(DerpModules.CreateDefinitions()));
        services.TryAddScoped<CustomerMasterOperations>();
        services.TryAddScoped<VendorMasterOperations>();
        services.TryAddScoped<ItemMasterOperations>();
        services.TryAddScoped<WarehouseMasterOperations>();
        services.TryAddScoped<AccountMasterOperations>();
        services.TryAddScoped<JournalMaintenance>();
        services.TryAddScoped<CustomerAddressOperations>();
        services.TryAddScoped<GlJournalOperations>();
        services.TryAddScoped<GlPeriodOperations>();
        services.TryAddScoped<GlReports>();
        services.TryAddScoped<FinancialBooksOperations>();
        services.TryAddScoped<LocalFinancialCompanyBinding>();
        services.TryAddScoped<DERP.Abstractions.IFinancialCompanyBinding>(sp => sp.GetRequiredService<LocalFinancialCompanyBinding>());
        services.TryAddScoped<DERP.PaymentTerms.PaymentTermOperations>();
        services.TryAddScoped<DERP.Planning.PlanningOperations>();
        services.TryAddScoped<DERP.Planning.InventoryPlanningInquiry>();
        services.TryAddScoped<DERP.Planning.AvailableToPromiseInquiry>();
        services.TryAddScoped<DERP.Planning.BulkProposalRefresh>();
        services.TryAddScoped<DERP.Planning.PurchaseProposalOperations>();
        // Accounting coordinators require reviewed account mappings. Their host factories remain explicit;
        // never silently install empty posting accounts or external HTTP/file adapters here.
        return services;
    }

    public static IServiceCollection AddDerpBusinessData(this IServiceCollection services, Action<DerpDataOptions> configure)
    {
        services.AddDerpApplicationServices();
        services.AddDerpDbContext<DERP.EventManagement.EventDbContext>(configure);
        services.AddDerpDbContext<DERP.Scheduling.SchedulingDbContext>(configure);
        services.AddDerpDbContext<DERP.RuntimeManagement.RuntimeDbContext>(configure);
        services.AddDerpSales(configure);
        services.AddDerpReceivables(configure);
        services.AddDerpPurchasing(configure);
        services.AddDerpPayables(configure);
        services.AddDerpGl(configure);
        services.AddDerpCustomers(configure);
        DERP.EdiIntegration.EdiServiceCollectionExtensions.AddDerpEdiIntegration(services, configure);
        services.AddDerpVendors(configure);
        services.AddDerpInventory(configure);
        services.AddDerpWarehouse(configure);
        services.AddDerpStock(configure);
        services.AddDerpConfiguration(configure);
        return services;
    }
}
