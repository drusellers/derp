using DERP.Receivables;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Receivables;

public sealed record CustomerTermsWidgetModel(Guid CustomerId, CustomerTermsSummary Terms, bool ShowCreditLimit = true);
public sealed class CustomerTermsConfiguration { public bool ShowCreditLimit { get; init; } = true; }

/// <summary>AR-owned contribution using a customer capability, independent of the owning screen's model.</summary>
public sealed class CustomerTermsWidget(CustomerTermsInquiry inquiry, RequestDataLoader reads) : IConfiguredWidgetLoader<ICustomerContext, CustomerTermsConfiguration, CustomerTermsWidgetModel>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Configured<ICustomerContext, CustomerTermsConfiguration, CustomerTermsWidgetModel, CustomerTermsWidget>(
            "receivables.customer-terms", "AR terms and credit", "DERP.Receivables",
            "/Views/Receivables/Widgets/_CustomerTerms.cshtml", "ReadCustomerFinancialSettings", ["main", "aside", "summary"], c => c.Customer.Id, requiredFeature: "receivables", usage: WidgetUsageDefinition.Display);

    public async Task<CustomerTermsWidgetModel> LoadAsync(ICustomerContext context, CustomerTermsConfiguration configuration, CancellationToken ct) =>
        new(context.Customer.Id, await reads.GetAsync("receivables.customer-terms", context.Customer.Id,
            "ReadCustomerFinancialSettings", context.Customer.Id, token => inquiry.Get(context.Customer.Id, token), ct), configuration.ShowCreditLimit);
}
