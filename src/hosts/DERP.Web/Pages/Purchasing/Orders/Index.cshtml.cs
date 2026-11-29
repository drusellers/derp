using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Purchasing;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Purchasing.Orders;

public sealed class IndexModel(PurchasingDbContext db, IOperationAuthorizer authorizer) : WritePageModel
{
    [BindProperty(SupportsGet = true), StringLength(100)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public PurchaseOrderStatus? Status { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    public bool Approvals => RouteData.Values["page"]?.ToString()?.EndsWith("/Approvals", StringComparison.Ordinal) == true;
    public IReadOnlyList<OrderRegisterRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadPurchaseOrders", Guid.Empty, ct)) throw new UnauthorizedAccessException();
        if (PageNumber < 1 || PageNumber > 100000 || Status is { } status && !Enum.IsDefined(status) || From > To)
            ModelState.AddModelError("", "Choose a valid page, status and date range.");
        if (!ModelState.IsValid) return Page();
        var query = Search?.Trim() ?? "";
        int? selectedStatus = Approvals ? 5 : Status is { } selected ? (int)selected : null;
        var rows = await db.Database.SqlQuery<OrderRegisterRow>($"""
            SELECT o.id AS "Id", o.order_number AS "Number", p.vendor_number || ' · ' || p.name AS "Partner", p.id AS "PartnerId",
                o.order_date AS "Date", o.status AS "Status",
                COALESCE((SELECT sum(round(l.quantity * l.unit_cost, 2)) FROM purchasing.purchase_order_lines l WHERE l.purchase_order_id = o.id), 0) AS "Total",
                (SELECT max(h.at) FROM purchasing.purchase_operations h WHERE h.purchase_order_id = o.id AND h.outcome = 'submitted') AS "SubmittedAt"
            FROM purchasing.purchase_orders o
            JOIN vendors.vendors p ON p.id = o.vendor_id
            WHERE ({query} = '' OR position(lower({query}) in lower(o.order_number || ' ' || p.vendor_number || ' ' || p.name)) > 0)
                AND ({selectedStatus}::integer IS NULL OR o.status = {selectedStatus})
                AND ({From}::date IS NULL OR o.order_date >= {From})
                AND ({To}::date IS NULL OR o.order_date <= {To})
            """).OrderBy(r => r.SubmittedAt).ThenBy(r => r.Number).Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        HasNext = rows.Count > 50;
        Rows = rows.Take(50).ToArray();
        foreach (var row in Rows)
            if (!await authorizer.IsAllowed("ReadPurchaseOrder", row.Id, ct)
                || !await authorizer.IsAllowed("ReadVendor", row.PartnerId, ct)) throw new UnauthorizedAccessException();
        return Page();
    }
}
