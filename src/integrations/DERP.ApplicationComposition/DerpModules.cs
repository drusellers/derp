using DERP.Abstractions.Modules;
using DERP.ModuleDeclarations;
using DERP.ModuleManagement;

namespace DERP.ApplicationComposition;

/// <summary>Explicit composition, shared by hosts. Does not start services or load business data.</summary>
public static class DerpModules
{
    public static IReadOnlyList<IModule> CreateDefinitions() => Array.AsReadOnly<IModule>(
    [
        new FunctionalDesignModule(),
        new OnboardingModule(),
        new DataLoaderModule(),
        new EDIModule(),
        new EdiIntegrationModule(),
        new PurchasingOperationsModule(),
        new SalesOperationsModule(),
        new AbstractionsModule(),
        new ConfigurationModule(),
        new DataModule(),
        new DatabaseAdministrationModule(),
        new EmailModule(),
        new IAMModule(),
        new LlmModule(),
        new ModuleManagementModule(),
        new EventManagementModule(),
        new SchedulingModule(),
        new RuntimeManagementModule(),
        new TaxModule(),
        new UserInterfaceManagementModule(),
        new ProcessesModule(),
        new GLModule(),
        new PayablesModule(),
        new PaymentTermsModule(),
        new ReceivablesModule(),
        new InventoryModule(),
        new PlanningModule(),
        new CustomersModule(),
        new VendorsModule(),
        new SalesModule(),
        new PurchasingModule(),
        new StockModule(),
        new WarehouseModule(),
        new WarehouseManagementModule(),
        new ApplicationCompositionModule()
    ]);

    public static ModuleRegistry CreateRegistry(IEnumerable<ModuleSurfaceContribution>? contributions = null) =>
        new(CreateDefinitions(), contributions);
}
