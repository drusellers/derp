using DERP.Customers;
using DERP.Web.Pages.MasterData;
using DERP.Web.Widgets.MasterRecords;

namespace DERP.Web.Widgets.Customers;

public interface ICustomerListContext : IMasterListContext;

public sealed class CustomerListWidget(CustomerMasterOperations masters) : IWidgetLoader<ICustomerListContext, MasterListResults>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<ICustomerListContext, MasterListResults, CustomerListWidget>(
            "customers.list-results", "Customer results", "DERP.Customers",
            "/Views/EntityRecords/Widgets/_MasterList.cshtml", "ReadCustomer", ["main"], _ => Guid.Empty,
            requiredFeature: "customers", usage: WidgetUsageDefinition.Display);

    public async Task<MasterListResults> LoadAsync(ICustomerListContext context, CancellationToken ct)
    {
        const int size = MasterListResults.PageSize;
        var offset = (context.PageNumber - 1) * size;
        IEnumerable<MasterRow> rows = !context.ValidSearch ? []
            : !string.IsNullOrWhiteSpace(context.Search)
                ? (await masters.Search(new(context.Search, true, size + 1, offset), ct))
                    .Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive))
                : (await masters.List(new(true, size + 1, offset), ct))
                    .Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive));
        var total = context.ValidSearch ? await masters.CountForList(context.Search, includeInactive: true, ct) : null;
        return MasterListResults.FromPage("Customer", "Customers", "customer.detail", context, rows, total);
    }
}
