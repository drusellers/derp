using System.ComponentModel.DataAnnotations;
using System.Globalization;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Web.Models;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Sales.Orders;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(SalesDbContext db, IOperationAuthorizer authorizer) : WritePageModel
{
    private const int PageSize = 50;
    private const int MaxPageNumber = 100000;

    [BindProperty(SupportsGet = true), StringLength(100)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public OrderStatus? Status { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    public bool Approvals => RouteData.Values["page"]?.ToString()?.EndsWith("/Approvals", StringComparison.Ordinal) == true;
    public IReadOnlyList<OrderRegisterRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }

    public ResultsPagination Pagination
    {
        get
        {
            var filters = new Dictionary<string, string>();
            if (Search is { } search) filters[nameof(Search)] = search;
            if (Status is { } status) filters[nameof(Status)] = status.ToString();
            if (From is { } from) filters[nameof(From)] = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (To is { } to) filters[nameof(To)] = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return new("Order", PageNumber, PageSize, Rows.Count, HasNext, TotalCount: null, filters, MaxPageNumber);
        }
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadOrders", Guid.Empty, ct)) throw new UnauthorizedAccessException();
        if (PageNumber < 1 || PageNumber > MaxPageNumber || Status is { } status && !Enum.IsDefined(status) || From > To)
            ModelState.AddModelError("", "Choose a valid page, status and date range.");
        if (!ModelState.IsValid) return Page();
        var query = Search?.Trim() ?? "";
        int? selectedStatus = Approvals ? 5 : Status is { } selected ? (int)selected : null;
        var rows = await db.Database.SqlQuery<OrderRegisterRow>($"""
            SELECT o.id AS "Id", o.order_number AS "Number", p.customer_number || ' · ' || p.name AS "Partner", p.id AS "PartnerId",
                o.order_date AS "Date", o.status AS "Status",
                o.total AS "Total",
                (SELECT max(h.at) FROM sales.order_operations h WHERE h.sales_order_id = o.id AND h.outcome = 'submitted') AS "SubmittedAt"
            FROM sales.sales_orders o
            JOIN customers.customers p ON p.id = o.customer_id
            WHERE ({query} = '' OR position(lower({query}) in lower(o.order_number || ' ' || p.customer_number || ' ' || p.name || ' ' || COALESCE(o.customer_purchase_order_number, ''))) > 0)
                AND ({selectedStatus}::integer IS NULL OR o.status = {selectedStatus})
                AND ({From}::date IS NULL OR o.order_date >= {From})
                AND ({To}::date IS NULL OR o.order_date <= {To})
            """).OrderBy(r => r.SubmittedAt).ThenBy(r => r.Number).Skip((PageNumber - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        HasNext = rows.Count > PageSize && PageNumber < MaxPageNumber;
        Rows = rows.Take(PageSize).ToArray();
        foreach (var row in Rows)
            if (!await authorizer.IsAllowed("ReadOrder", row.Id, ct)
                || !await authorizer.IsAllowed("ReadCustomer", row.PartnerId, ct)) throw new UnauthorizedAccessException();
        return Page();
    }
}
