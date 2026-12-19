using DERP.Inventory;
using DERP.Vendors;
using DERP.Web.Models;
using DERP.Web.Pages.MasterData;

namespace DERP.Web.Widgets.MasterRecords;

public interface IMasterListContext
{
    string? Search { get; }
    int PageNumber { get; }
    bool ValidSearch { get; }
}

// Distinct capabilities keep list widgets out of one another's layout editors.
public interface IItemListContext : IMasterListContext;
public interface IVendorListContext : IMasterListContext;

public sealed record MasterListResults(string Singular, string Plural, string DetailRoute, string? Search,
    int PageNumber, bool ValidSearch, IReadOnlyList<MasterRow> Rows, bool HasNext, long? TotalCount)
{
    public const int PageSize = 50;
    public const int MaxPageNumber = 100000;
    public ResultsPagination Pagination => new(Singular, PageNumber, PageSize, Rows.Count, HasNext, TotalCount,
        Search is { } search ? new() { ["Search"] = search } : [], MaxPageNumber);

    public static MasterListResults FromPage(string singular, string plural, string detailRoute,
        IMasterListContext context, IEnumerable<MasterRow> page, long? total)
    {
        var loaded = page.Take(PageSize + 1).ToArray();
        var hasMore = loaded.Length > PageSize;
        var rows = hasMore ? loaded[..PageSize] : loaded;
        var end = (context.PageNumber - 1) * PageSize + rows.Length;
        // The count is a separate read. Don't show a contradictory range if records changed between reads.
        if (total is { } count)
        {
            var consistent = rows.Length == 0 ? count <= end : hasMore ? count > end : count == end;
            if (!consistent) total = null;
        }
        return new(singular, plural, detailRoute, context.Search, context.PageNumber, context.ValidSearch,
            rows, hasMore && context.PageNumber < MaxPageNumber, total);
    }
}

public sealed class ItemListWidget(ItemMasterOperations masters) : IWidgetLoader<IItemListContext, MasterListResults>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<IItemListContext, MasterListResults, ItemListWidget>(
            "inventory.items.list-results", "Item results", "DERP.Inventory",
            "/Views/EntityRecords/Widgets/_MasterList.cshtml", "ReadItem", ["main"], _ => Guid.Empty,
            requiredFeature: "inventory", usage: WidgetUsageDefinition.Display);

    public async Task<MasterListResults> LoadAsync(IItemListContext context, CancellationToken ct)
    {
        const int size = MasterListResults.PageSize;
        var rows = context.ValidSearch
            ? (await masters.List(new(size + 1, (context.PageNumber - 1) * size, context.Search), ct))
                .Select(row => new MasterRow(row.Id, row.Number, row.Name, null))
            : [];
        var total = context.ValidSearch ? await masters.CountForList(context.Search, ct) : null;
        return MasterListResults.FromPage("Item", "Items", "item.detail", context, rows, total);
    }
}

public sealed class VendorListWidget(VendorMasterOperations masters) : IWidgetLoader<IVendorListContext, MasterListResults>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<IVendorListContext, MasterListResults, VendorListWidget>(
            "purchasing.vendors.list-results", "Vendor results", "DERP.Vendors",
            "/Views/EntityRecords/Widgets/_MasterList.cshtml", "ReadVendor", ["main"], _ => Guid.Empty,
            requiredFeature: "vendors", usage: WidgetUsageDefinition.Display);

    public async Task<MasterListResults> LoadAsync(IVendorListContext context, CancellationToken ct)
    {
        const int size = MasterListResults.PageSize;
        var rows = context.ValidSearch
            ? (await masters.List(new(true, size + 1, (context.PageNumber - 1) * size, context.Search), ct))
                .Select(row => new MasterRow(row.Id, row.Number, row.Name, row.IsActive))
            : [];
        var total = context.ValidSearch ? await masters.CountForList(context.Search, includeInactive: true, ct) : null;
        return MasterListResults.FromPage("Vendor", "Vendors", "vendor.detail", context, rows, total);
    }
}
