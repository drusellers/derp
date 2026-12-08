using DERP.Sales;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.Sales;

public sealed class CustomerOpenOrdersWidget(CustomerOpenOrdersInquiry inquiry, RequestDataLoader reads)
    : IWidgetLoader<ICustomerContext, CustomerOpenOrdersSummary>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<ICustomerContext, CustomerOpenOrdersSummary, CustomerOpenOrdersWidget>(
            "sales.customer-open-orders", "Open sales orders", "DERP.Sales",
            "/Views/Sales/Widgets/_CustomerOpenOrders.cshtml", "ReadCustomerSalesOrders", ["main", "aside"],
            c => c.Customer.Id, requiredFeature: "sales", usage: WidgetUsageDefinition.Display);

    public Task<CustomerOpenOrdersSummary> LoadAsync(ICustomerContext context, CancellationToken ct) =>
        reads.GetAsync("sales.customer-open-orders", context.Customer.Id, "ReadCustomerSalesOrders", context.Customer.Id,
            token => inquiry.Get(context.Customer.Id, token), ct);
}
