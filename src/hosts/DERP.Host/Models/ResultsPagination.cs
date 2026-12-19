using System.Globalization;

namespace DERP.Web.Models;

public sealed record ResultsPagination(string ItemName, int PageNumber, int PageSize, int RowCount, bool HasNext,
    long? TotalCount, Dictionary<string, string> Filters, int MaxPageNumber = 100000)
{
    public int Offset => (PageNumber - 1) * PageSize;
    private int LastPage => TotalCount is > 0 ? (int)Math.Min(MaxPageNumber, (TotalCount.Value - 1) / PageSize + 1) : 1;
    public int PreviousPage => TotalCount.HasValue ? Math.Min(PageNumber - 1, LastPage) : PageNumber - 1;

    public Dictionary<string, string> RouteValues(int pageNumber) =>
        new(Filters) { ["PageNumber"] = pageNumber.ToString(CultureInfo.InvariantCulture) };

    public IEnumerable<int> PageLinks()
    {
        if (LastPage <= 7) return Enumerable.Range(1, LastPage);
        var current = Math.Min(PageNumber, LastPage);
        if (current <= 3) return [1, 2, 3, 4, LastPage];
        if (current >= LastPage - 2) return [1, LastPage - 3, LastPage - 2, LastPage - 1, LastPage];
        return [1, current - 1, current, current + 1, LastPage];
    }
}
