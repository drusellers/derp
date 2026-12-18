using DERP.EdiIntegration;
using DERP.EventManagement;
using DERP.UserInterfaceManagement;
using DERP.Configuration;
using DERP.Llm;
using DERP.FunctionalDesign;
using DERP.Onboarding;
using DERP.Customers;
using DERP.GL;
using DERP.IAM;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using DERP.Stock;
using DERP.Sales;
using DERP.Receivables;
using DERP.Purchasing;
using DERP.Payables;
using DERP.Planning;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ParadeDB.EntityFrameworkCore.Extensions;

namespace DERP.Migrations;

/// <summary>Standalone migration contexts; never boots the web host or its database configuration provider.</summary>
public static class ModuleContexts
{
    // Used only to construct models/generate SQL offline. Applying migrations requires an explicit connection.
    public const string DesignTimeConnection = "Host=localhost;Port=54329;Database=derp;Username=derp;Password=derp";

    public static DbContextOptions<T> Options<T>(string schema, string? connectionString = null) where T : DbContext =>
        new DbContextOptionsBuilder<T>()
            .UseNpgsql(DERP.Data.PostgresApplicationName.Apply(
                connectionString ?? Environment.GetEnvironmentVariable("ConnectionStrings__Derp") ?? DesignTimeConnection, "derp/migrations"),
                pg => pg.UseParadeDb().MigrationsAssembly(typeof(ModuleContexts).Assembly.FullName)
                    .MigrationsHistoryTable("__EFMigrationsHistory", schema))
            .Options;

    public static DbContext[] CreateAll(string? connectionString = null) =>
    [
        new SystemDbContext(Options<SystemDbContext>(SystemDbContext.Schema, connectionString)),
        new EventDbContext(Options<EventDbContext>(EventDbContext.Schema, connectionString)),
        new DERP.Scheduling.SchedulingDbContext(Options<DERP.Scheduling.SchedulingDbContext>(DERP.Scheduling.SchedulingDbContext.Schema, connectionString)),
        new DERP.RuntimeManagement.RuntimeDbContext(Options<DERP.RuntimeManagement.RuntimeDbContext>(DERP.RuntimeManagement.RuntimeDbContext.Schema, connectionString)),
        new ConfigurationDbContext(Options<ConfigurationDbContext>(ConfigurationDataDefaults.Schema, connectionString)),
        new UiDbContext(Options<UiDbContext>(UiDbContext.Schema, connectionString)),
        new LlmDbContext(Options<LlmDbContext>(LlmDbContext.Schema, connectionString)),
        new IamDbContext(Options<IamDbContext>(IamDataDefaults.Schema, connectionString)),
        new DERP.PaymentTerms.PaymentTermsDbContext(Options<DERP.PaymentTerms.PaymentTermsDbContext>(DERP.PaymentTerms.PaymentTermsDbContext.Schema, connectionString)),
        new CustomersDbContext(Options<CustomersDbContext>(CustomersDbContext.Schema, connectionString)),
        new VendorsDbContext(Options<VendorsDbContext>(VendorsDbContext.Schema, connectionString)),
        new InventoryDbContext(Options<InventoryDbContext>(InventoryDbContext.Schema, connectionString)),
        new EdiDbContext(Options<EdiDbContext>(EdiDbContext.Schema, connectionString)),
        new WarehouseDbContext(Options<WarehouseDbContext>(WarehouseDbContext.Schema, connectionString)),
        new StockDbContext(Options<StockDbContext>(StockDbContext.Schema, connectionString)),
        new GlDbContext(Options<GlDbContext>(GlDbContext.Schema, connectionString)),
        new SalesDbContext(Options<SalesDbContext>(SalesDbContext.Schema, connectionString)),
        new PurchasingDbContext(Options<PurchasingDbContext>(PurchasingDbContext.Schema, connectionString)),
        new ReceivablesDbContext(Options<ReceivablesDbContext>(ReceivablesDbContext.Schema, connectionString)),
        new PayablesDbContext(Options<PayablesDbContext>(PayablesDbContext.Schema, connectionString)),
        new PlanningDbContext(Options<PlanningDbContext>(PlanningDbContext.Schema, connectionString)),
        new FunctionalDesignDbContext(Options<FunctionalDesignDbContext>(FunctionalDesignDbContext.Schema, connectionString)),
        new OnboardingDbContext(Options<OnboardingDbContext>(OnboardingDbContext.Schema, connectionString)),
        new WarehouseManagementDbContext(Options<WarehouseManagementDbContext>(WarehouseManagementDbContext.Schema, connectionString)),
    ];
}

public sealed class SchedulingContextFactory : IDesignTimeDbContextFactory<DERP.Scheduling.SchedulingDbContext>
{
    public DERP.Scheduling.SchedulingDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<DERP.Scheduling.SchedulingDbContext>(DERP.Scheduling.SchedulingDbContext.Schema));
}

public sealed class RuntimeContextFactory : IDesignTimeDbContextFactory<DERP.RuntimeManagement.RuntimeDbContext>
{
    public DERP.RuntimeManagement.RuntimeDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<DERP.RuntimeManagement.RuntimeDbContext>(DERP.RuntimeManagement.RuntimeDbContext.Schema));
}

public sealed class EventContextFactory : IDesignTimeDbContextFactory<EventDbContext>
{
    public EventDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<EventDbContext>(EventDbContext.Schema));
}

public sealed class WarehouseManagementContextFactory : IDesignTimeDbContextFactory<WarehouseManagementDbContext>
{
    public WarehouseManagementDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<WarehouseManagementDbContext>(WarehouseManagementDbContext.Schema));
}

public sealed class UiContextFactory : IDesignTimeDbContextFactory<UiDbContext>
{
    public UiDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<UiDbContext>(UiDbContext.Schema));
}

public sealed class PaymentTermsContextFactory : IDesignTimeDbContextFactory<DERP.PaymentTerms.PaymentTermsDbContext>
{
    public DERP.PaymentTerms.PaymentTermsDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<DERP.PaymentTerms.PaymentTermsDbContext>(DERP.PaymentTerms.PaymentTermsDbContext.Schema));
}

public sealed class OnboardingContextFactory : IDesignTimeDbContextFactory<OnboardingDbContext>
{
    public OnboardingDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<OnboardingDbContext>(OnboardingDbContext.Schema));
}

public sealed class FunctionalDesignContextFactory : IDesignTimeDbContextFactory<FunctionalDesignDbContext>
{
    public FunctionalDesignDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<FunctionalDesignDbContext>(FunctionalDesignDbContext.Schema));
}

public sealed class PlanningContextFactory : IDesignTimeDbContextFactory<PlanningDbContext>
{
    public PlanningDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<PlanningDbContext>(PlanningDbContext.Schema));
}

public sealed class SystemContextFactory : IDesignTimeDbContextFactory<SystemDbContext>
{
    public SystemDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<SystemDbContext>(SystemDbContext.Schema));
}

public sealed class ConfigurationContextFactory : IDesignTimeDbContextFactory<ConfigurationDbContext>
{
    public ConfigurationDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<ConfigurationDbContext>(ConfigurationDataDefaults.Schema));
}

public sealed class IamContextFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public IamDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<IamDbContext>(IamDataDefaults.Schema));
}

public sealed class CustomersContextFactory : IDesignTimeDbContextFactory<CustomersDbContext>
{
    public CustomersDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<CustomersDbContext>(CustomersDbContext.Schema));
}

public sealed class EdiContextFactory : IDesignTimeDbContextFactory<EdiDbContext>
{
    public EdiDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<EdiDbContext>(EdiDbContext.Schema));
}

public sealed class VendorsContextFactory : IDesignTimeDbContextFactory<VendorsDbContext>
{
    public VendorsDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<VendorsDbContext>(VendorsDbContext.Schema));
}

public sealed class InventoryContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<InventoryDbContext>(InventoryDbContext.Schema));
}

public sealed class WarehousesContextFactory : IDesignTimeDbContextFactory<WarehouseDbContext>
{
    public WarehouseDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<WarehouseDbContext>(WarehouseDbContext.Schema));
}

public sealed class StockContextFactory : IDesignTimeDbContextFactory<StockDbContext>
{
    public StockDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<StockDbContext>(StockDbContext.Schema));
}

public sealed class SalesContextFactory : IDesignTimeDbContextFactory<SalesDbContext>
{
    public SalesDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<SalesDbContext>(SalesDbContext.Schema));
}

public sealed class PurchasingContextFactory : IDesignTimeDbContextFactory<PurchasingDbContext>
{
    public PurchasingDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<PurchasingDbContext>(PurchasingDbContext.Schema));
}

public sealed class ReceivablesContextFactory : IDesignTimeDbContextFactory<ReceivablesDbContext>
{
    public ReceivablesDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<ReceivablesDbContext>(ReceivablesDbContext.Schema));
}

public sealed class PayablesContextFactory : IDesignTimeDbContextFactory<PayablesDbContext>
{
    public PayablesDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<PayablesDbContext>(PayablesDbContext.Schema));
}

public sealed class GlContextFactory : IDesignTimeDbContextFactory<GlDbContext>
{
    public GlDbContext CreateDbContext(string[] args) =>
        new(ModuleContexts.Options<GlDbContext>(GlDbContext.Schema));
}

public sealed class LlmContextFactory : IDesignTimeDbContextFactory<LlmDbContext>
{
    public LlmDbContext CreateDbContext(string[] args) => new(ModuleContexts.Options<LlmDbContext>(LlmDbContext.Schema));
}
