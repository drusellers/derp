using DERP.Customers;
using DERP.Web.Pages.MasterData;

namespace DERP.Web.Widgets.Customers;

public interface ICustomerListContext
{
    string? Search { get; }
    int PageNumber { get; }
    bool ValidSearch { get; }
}

public sealed record CustomerListModel(string? Search, int PageNumber, bool ValidSearch,
    IReadOnlyList<MasterRow> Rows, bool HasNext);

public sealed class CustomerListWidget(CustomerMasterOperations masters) : IWidgetLoader<ICustomerListContext, CustomerListModel>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<ICustomerListContext, CustomerListModel, CustomerListWidget>(
            "customers.list-results", "Customer results", "DERP.Customers",
            "/Views/Customers/Widgets/_CustomerList.cshtml", "ReadCustomer", ["main"], _ => Guid.Empty,
            requiredFeature: "customers", usage: WidgetUsageDefinition.Display);

    public async Task<CustomerListModel> LoadAsync(ICustomerListContext context, CancellationToken ct)
    {
        if (!context.ValidSearch) return new(context.Search, context.PageNumber, false, [], false);
        var page = !string.IsNullOrWhiteSpace(context.Search)
            ? (await masters.Search(new(context.Search, true, 51, (context.PageNumber - 1) * 50), ct))
                .Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive)).ToArray()
            : (await masters.List(new(true, 51, (context.PageNumber - 1) * 50), ct))
                .Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive)).ToArray();
        return new(context.Search, context.PageNumber, true, page.Take(50).ToArray(), page.Length > 50);
    }
}
