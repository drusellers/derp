using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Customers;

public sealed record CustomerDetailsModel(string Number, bool IsActive, string? ContactName, string? Email, string? Phone, bool ShowContactDetails = true);
public sealed class CustomerDetailsConfiguration { public bool ShowContactDetails { get; init; } = true; }

/// <summary>Projects the shared authorized context; no repeat entity lookup or database access.</summary>
public sealed class CustomerDetailsWidget : IConfiguredWidgetLoader<ICustomerContext, CustomerDetailsConfiguration, CustomerDetailsModel>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Configured<ICustomerContext, CustomerDetailsConfiguration, CustomerDetailsModel, CustomerDetailsWidget>(
            "sales.customer-details", "Customer details", "DERP.Customers",
            "/Views/Customers/Widgets/_CustomerDetails.cshtml", "ReadCustomer", ["main", "aside"], c => c.Customer.Id, requiredFeature: "customers", usage: WidgetUsageDefinition.Display);

    public Task<CustomerDetailsModel> LoadAsync(ICustomerContext context, CustomerDetailsConfiguration configuration, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var customer = context.Customer;
        return Task.FromResult(new CustomerDetailsModel(customer.Number, customer.IsActive,
            customer.ContactName, customer.Email, customer.Phone, configuration.ShowContactDetails));
    }
}
