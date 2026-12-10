using DERP.Web.Widgets.Customers;
using DERP.Web.Widgets.MasterRecords;
using DERP.Processes;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Processes;

public sealed record ProcessOrientationModel(ProcessDefinition Definition, string Explanation, bool ShowObjectives);

// Host adapters for the existing typed screen contexts. No business reads or command implementations.
public sealed class CustomerProcessOrientation(ProcessRegistry registry)
    : IConfiguredWidgetLoader<ICustomerContext, InstructionalConfiguration, ProcessOrientationModel>
{
    public static readonly WidgetDefinition Definition = WidgetDefinition.Configured<ICustomerContext, InstructionalConfiguration, ProcessOrientationModel, CustomerProcessOrientation>(
        "processes.otc.orientation", "Order to Cash orientation", "DERP.Processes", "/Views/Processes/_Orientation.cshtml",
        "ReadCustomer", ["instructional"], c => c.Customer.Id, "processes", processKey: "order-to-cash", applicable: c => c.Customer.IsActive);
    public Task<ProcessOrientationModel> LoadAsync(ICustomerContext context, InstructionalConfiguration configuration, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new ProcessOrientationModel(registry.Find("order-to-cash")!,
            "The customer master identifies the trading partner. Sales owns the commercial commitment; warehouse work fulfills it; receivables and cash applications track settlement. This orientation does not evaluate an order or imply that any activity is complete.", configuration.ShowObjectives));
    }
}
public sealed class VendorProcessOrientation(ProcessRegistry registry)
    : IConfiguredWidgetLoader<IVendorScreenContext, InstructionalConfiguration, ProcessOrientationModel>
{
    public static readonly WidgetDefinition Definition = WidgetDefinition.Configured<IVendorScreenContext, InstructionalConfiguration, ProcessOrientationModel, VendorProcessOrientation>(
        "processes.ptp.orientation", "Procure to Pay orientation", "DERP.Processes", "/Views/Processes/_Orientation.cshtml",
        "ReadVendor", ["instructional"], c => c.Vendor.Id, "processes", processKey: "procure-to-pay", applicable: c => c.Vendor.IsActive);
    public Task<ProcessOrientationModel> LoadAsync(IVendorScreenContext context, InstructionalConfiguration configuration, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new ProcessOrientationModel(registry.Find("procure-to-pay")!,
            "The vendor master identifies the supplier. A purchase order commits to buying; receiving records physical goods and accruals; vendor invoices, payments and applications have separate financial effects. This orientation does not evaluate a purchase order or imply completion.", configuration.ShowObjectives));
    }
}
public static class ProcessInstructionalWidgets
{
    public static IServiceCollection AddProcessInstructionalWidgets(this IServiceCollection services)
    {
        services.AddScoped<CustomerProcessOrientation>();
        services.AddSingleton(CustomerProcessOrientation.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(CustomerScreens.Detail, "instructional", CustomerProcessOrientation.Definition.Key, 1000));
        services.AddScoped<VendorProcessOrientation>();
        services.AddSingleton(VendorProcessOrientation.Definition);
        services.AddSingleton(new DefaultWidgetPlacement(VendorScreens.Detail, "instructional", VendorProcessOrientation.Definition.Key, 1000));
        return services;
    }
}
