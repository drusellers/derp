using System.Data;
using DERP.Abstractions;
using DERP.FunctionalDesign;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Processes;

public sealed record WorkLink(string Page, string Label, Guid? Id = null, string? Operation = null);
public sealed record WorkRow(Guid Id, string Label, DateOnly? Date, string Reason, WorkLink Link);
public sealed record WorkSection(string Id, string Title, int Page, long? Count, IReadOnlyList<WorkRow> Rows,
    bool Unavailable = false)
{
    public bool HasNext => Page < 100000 && Count > (long)Page * OpenWorkQuery.PageSize;
}

/// <summary>Read-only web composition, not a task store or command/eligibility evaluator.</summary>
public sealed class OpenWorkQuery(NpgsqlDataSource source, IOperationAuthorizer authorizer, TimeProvider clock,
    PurchaseProposalOperations proposals, FunctionalDesignOperations design,
    DERP.Inventory.InventoryDbContext items, DERP.Warehouse.WarehouseDbContext warehouses)
{
    public const int PageSize = 20;
    public static int Page(IQueryCollection query, string section)
    {
        if (!query.TryGetValue(section + "Page", out var value)) return 1;
        if (value.Count != 1 || !int.TryParse(value[0], out var page) || page is < 1 or > 100000)
            throw new ArgumentException("Work page numbers must be between 1 and 100000.");
        return page;
    }

    public static IReadOnlyList<WorkLink> Shortcuts(string role) => role switch
    {
        "sales" => [new("/OrderToCash/Orders/New", "Create sales order")],
        "purchasing" => [new("/Planning/Proposals/Index", "Review purchase proposals"), new("/ProcureToPay/Orders/New", "Create purchase order")],
        "planning" => [new("/Inventory/Index", "Inventory by item and warehouse"), new("/Planning/Shortages", "Inspect shortages"), new("/Planning/Proposals/Index", "Review and refresh proposals")],
        "warehouse" => [new("/OrderToCash/Orders/Index", "Sales orders"), new("/ProcureToPay/Orders/Index", "Purchase orders")],
        "receivables" => [new("/OrderToCash/Receipts/New", "Record customer receipt")],
        "payables" => [new("/ProcureToPay/Payments/New", "Record vendor payment")],
        "accounting" => [new("/Finance/Journals/New", "Create journal"), new("/Finance/TrialBalance", "Review trial balance and reconcile")],
        "setup" => [new("/FunctionalDesign/Index", "Start or review setup"), new("/Setup/Roles", "Review ERP responsibilities")],
        ErpRoles.AdministratorId => [new("/Administration/Index", "Open System Administration")],
        _ => throw new ArgumentException("Unknown workspace role.")
    };

    public async Task<IReadOnlyList<WorkSection>> Load(string role, IQueryCollection query, CancellationToken ct)
    {
        // Validate every section before touching the database, including owner-specific queues.
        var specs = Specs(role);
        var pages = specs.ToDictionary(s => s.Id, s => Page(query, s.Id));
        var result = new List<WorkSection>();
        foreach (var spec in specs)
        {
            var page = pages[spec.Id];
            try
            {
                result.Add(spec.Id switch
                {
                    "proposals" => await ProposalWork(page, ct),
                    "interviews" => await InterviewWork(page, ct),
                    _ => await Read(spec, page, ct)
                });
            }
            catch (UnauthorizedAccessException)
            {
                result.Add(new(spec.Id, spec.Title, page, null, [], true));
            }
            catch (NpgsqlException ex)
            {
                Serilog.Log.Warning(ex, "Open Work section {Section} could not be read", spec.Id);
                result.Add(new(spec.Id, spec.Title, page, null, [], true));
            }
        }
        return result;
    }

    private async Task<WorkSection> ProposalWork(int page, CancellationToken ct)
    {
        var work = await proposals.OutstandingWork(page, ct);
        var itemIds = work.Rows.Select(p => p.ItemId).Distinct().ToArray();
        var warehouseIds = work.Rows.Select(p => p.WarehouseId).Distinct().ToArray();
        var itemLabels = await items.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var warehouseLabels = await warehouses.Warehouses.AsNoTracking().Where(l => warehouseIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        return new("proposals", "Review outstanding purchase proposals", page, work.Count,
            work.Rows.Select(p => new WorkRow(p.Id, itemLabels[p.ItemId] + " / " + warehouseLabels[p.WarehouseId],
                p.NeedDate, $"{p.Remaining:0.####} remaining to convert. Retained recommendation; review current demand before buying.",
                new("/Planning/Proposals/Details", "Review proposal", p.Id))).ToArray());
    }

    private async Task<WorkSection> InterviewWork(int page, CancellationToken ct)
    {
        var work = await design.DraftWork(page, ct);
        return new("interviews", "Complete draft setup interviews", page, work.Count,
            work.Rows.Select(d => new WorkRow(d.Id, d.Name, null, "Draft answers need review; configuration is not yet applied.",
                new("/FunctionalDesign/Details", "Continue interview", d.Id))).ToArray());
    }

    private sealed record Spec(string Id, string Title, string Sql = "", string Page = "", string Permission = "", string Dependencies = "");

    private async Task<WorkSection> Read(Spec spec, int page, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
            await readOnly.ExecuteNonQueryAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        NpgsqlCommand Command(string sql)
        {
            var cmd = new NpgsqlCommand(sql, connection, transaction);
            cmd.Parameters.AddWithValue("today", today);
            cmd.Parameters.AddWithValue("offset", (page - 1) * PageSize);
            return cmd;
        }
        // Authorize all counted resources, not just this page. Stream keys, not entity graphs.
        // Dependencies include the documents whose quantities/applications determine membership.
        await using (var permission = Command($"WITH work AS ({spec.Sql}) SELECT DISTINCT '{spec.Permission}' AS verb, resource_id FROM work {spec.Dependencies}"))
        await using (var reader = await permission.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                if (!await authorizer.IsAllowed(reader.GetString(0), reader.GetGuid(1), ct))
                    throw new UnauthorizedAccessException("Open Work read denied.");
        }
        long count;
        await using (var counter = Command($"SELECT count(*) FROM ({spec.Sql}) work"))
            count = (long)(await counter.ExecuteScalarAsync(ct))!;
        var rows = new List<WorkRow>();
        await using (var command = Command($"SELECT id, resource_id, label, work_date, reason, operation FROM ({spec.Sql}) work ORDER BY work_date NULLS FIRST, label, id LIMIT 20 OFFSET @offset"))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                rows.Add(new(reader.GetGuid(0), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3),
                    reader.GetString(4), new(spec.Page, reader.IsDBNull(5) ? "Review" : ActionLabel(reader.GetString(5)), reader.GetGuid(1),
                        reader.IsDBNull(5) ? null : reader.GetString(5))));
        }
        await transaction.CommitAsync(ct);
        return new(spec.Id, spec.Title, page, count, rows);
    }

    private static string ActionLabel(string operation) => operation switch
    {
        "PrepareInvoice" => "Prepare remaining invoice",
        "Submit" => "Complete and review draft",
        "Revise" => "Review rejection and revise",
        "Receive" => "Review remaining receipt",
        "Ship" => "Review remaining shipment",
        "Schedule" => "Review schedule",
        "Close" => "Review and close order",
        "Post" => "Review and post",
        "Apply" => "Review and apply posted cash",
        _ => "Review"
    };

    private static IReadOnlyList<Spec> Specs(string role) => role switch
    {
        "sales" => [DraftOrders(false), PendingOrders(false)],
        "purchasing" => [new("proposals", "Review outstanding purchase proposals"), DraftOrders(true), PendingOrders(true),
            Physical(true, true), ClosePurchases()],
        "planning" => [Schedules(false), Schedules(true)],
        "warehouse" => [Physical(false), Physical(true)],
        "receivables" => [BillOrders(false), Invoices(false, false), Cash(false, false), Invoices(false, true), Cash(false, true)],
        "payables" => [BillOrders(true), Invoices(true, false), Cash(true, false), Invoices(true, true), Cash(true, true)],
        "accounting" => [new("journals", "Review unposted manual journals", """
            SELECT id, id resource_id, description label, accounting_date work_date,
                'Review lines and validate before posting.' reason, NULL::text operation
            FROM gl.journal_entries WHERE status IN ('Draft', 'Validated') AND source_module IS NULL
            """, "/Finance/Journals/Details", "ReadJournal")],
        "setup" => [new("interviews", "Complete draft setup interviews")],
        ErpRoles.AdministratorId => [],
        _ => throw new ArgumentException("Unknown workspace role.")
    };

    // Identifiers here are fixed application constants; no request data enters SQL text.
    private static string OrderPage(bool purchase) => purchase ? "/ProcureToPay/Orders/Details" : "/OrderToCash/Orders/Details";
    private static string OrderPermission(bool purchase) => purchase ? "ReadPurchaseOrder" : "ReadOrder";
    private static string Orders(bool purchase) => purchase ? "purchasing.purchase_orders" : "sales.sales_orders";
    private static string Lines(bool purchase) => purchase ? "purchasing.purchase_order_lines" : "sales.sales_order_lines";
    private static string OrderFk(bool purchase) => purchase ? "purchase_order_id" : "sales_order_id";
    private static string LineFk(bool purchase) => purchase ? "purchase_order_line_id" : "sales_order_line_id";
    private static string SchedulesTable(bool purchase) => purchase ? "purchasing.line_schedules" : "sales.line_schedules";
    private static string ScheduleDate(bool purchase) => purchase ? "expected_date" : "need_date";
    private static string Moved(bool purchase) => purchase ? "purchasing.purchase_receipt_lines" : "sales.shipment_lines";
    private static string Finance(bool purchase) => purchase ? "payables" : "receivables";
    private static string Outstanding(bool purchase) => $"l.quantity > COALESCE((SELECT sum(m.quantity) FROM {Moved(purchase)} m WHERE m.{LineFk(purchase)} = l.id), 0)";
    private static string Billed(bool purchase) => $"COALESCE((SELECT sum(il.quantity) FROM {Finance(purchase)}.invoice_lines il JOIN {Finance(purchase)}.invoices i ON i.id = il.invoice_id WHERE il.{LineFk(purchase)} = l.id AND i.status <> 2), 0)";

    private static Spec DraftOrders(bool purchase) => new("draft-orders", purchase ? "Review draft and rejected purchase orders" : "Complete draft and rejected sales orders", $"""
        SELECT id, id resource_id, order_number label, order_date work_date,
            CASE WHEN status = 2 THEN 'Read the rejection, revise and correct the cause.' ELSE 'Complete agreed lines and review the draft before submission.' END reason,
            CASE WHEN status = 2 THEN 'Revise' ELSE 'Submit' END operation
        FROM {Orders(purchase)} WHERE status IN (0, 2)
        """, OrderPage(purchase), OrderPermission(purchase));

    private static Spec PendingOrders(bool purchase) => new("order-approvals", "Review orders awaiting approval", $"""
        SELECT o.id, o.id resource_id, o.order_number label, max(h.at)::date work_date,
            'Review submitted content. Approve or return for changes; self-approval is allowed.' reason, NULL::text operation
        FROM {Orders(purchase)} o
        JOIN {(purchase ? "purchasing.purchase_operations" : "sales.order_operations")} h ON h.{OrderFk(purchase)} = o.id AND h.outcome = 'submitted'
        WHERE o.status = 5 GROUP BY o.id
        """, purchase ? "/Purchasing/Orders/Details" : "/Sales/Orders/Details", OrderPermission(purchase));

    private static Spec Physical(bool purchase, bool overdueOnly = false)
    {
        var date = ScheduleDate(purchase);
        return new(overdueOnly ? "overdue-supply" : purchase ? "receiving" : "shipping",
            overdueOnly ? "Follow up overdue incoming supply" : purchase ? "Receive remaining goods" : "Ship remaining goods", $"""
            SELECT o.id, o.id resource_id, o.order_number label, min(s.{date}) work_date,
                CASE WHEN bool_or(s.id IS NULL) THEN 'Schedule needed. ' ELSE '' END ||
                '{(overdueOnly ? "Expected date has passed; confirm delivery with the vendor." : "Outstanding quantities remain. Check funding, stock and business rules on the order.")}' reason,
                '{(overdueOnly ? "Schedule" : purchase ? "Receive" : "Ship")}'::text operation
            FROM {Orders(purchase)} o JOIN {Lines(purchase)} l ON l.{OrderFk(purchase)} = o.id
            LEFT JOIN {SchedulesTable(purchase)} s ON s.{LineFk(purchase)} = l.id
            WHERE o.status = 1 AND {Outstanding(purchase)} {(overdueOnly ? $"AND s.{date} < @today" : "")}
            GROUP BY o.id
            """, overdueOnly ? OrderPage(purchase) : purchase ? "/Warehouse/Receive" : "/Warehouse/Fulfill", OrderPermission(purchase), PhysicalReads(purchase));
    }

    private static Spec Schedules(bool purchase) => new(purchase ? "supply-schedules" : "demand-schedules",
        purchase ? "Plan missing or overdue supply schedules · line tasks" : "Plan missing or overdue demand schedules · line tasks", $"""
        SELECT l.id, o.id resource_id, o.order_number || ' · line ' || l.line_number label, s.{ScheduleDate(purchase)} work_date,
            CASE WHEN s.id IS NULL THEN 'Set a warehouse and date for outstanding quantities.' ELSE 'Date has passed with quantities still outstanding. Review the schedule.' END reason,
            'Schedule'::text operation
        FROM {Orders(purchase)} o JOIN {Lines(purchase)} l ON l.{OrderFk(purchase)} = o.id
        LEFT JOIN {SchedulesTable(purchase)} s ON s.{LineFk(purchase)} = l.id
        WHERE o.status = 1 AND {Outstanding(purchase)} AND (s.id IS NULL OR s.{ScheduleDate(purchase)} < @today)
        """, OrderPage(purchase), OrderPermission(purchase), PhysicalReads(purchase) + ScheduleReads(purchase));

    private static Spec BillOrders(bool purchase) => new("billing", purchase ? "Prepare remaining received vendor bills" : "Prepare remaining customer bills", $"""
        SELECT o.id, o.id resource_id, o.order_number label, o.order_date work_date,
            'Quantities remain outside noncancelled invoices. Review and prepare a draft bill.' reason, 'PrepareInvoice'::text operation
        FROM {Orders(purchase)} o WHERE o.status = 1 AND EXISTS (
            SELECT 1 FROM {Lines(purchase)} l WHERE l.{OrderFk(purchase)} = o.id AND
            {(purchase ? $"COALESCE((SELECT sum(m.quantity) FROM {Moved(true)} m WHERE m.purchase_order_line_id = l.id), 0)" : "l.quantity")} > {Billed(purchase)})
        """, OrderPage(purchase), OrderPermission(purchase), InvoiceReads(purchase) + (purchase ? PhysicalReads(true) : ""));

    private static Spec ClosePurchases() => new("close-orders", "Review completed purchase orders for closure", $"""
        SELECT o.id, o.id resource_id, o.order_number label, o.order_date work_date,
            'All ordered quantities are received and covered by posted invoices. Closing does not settle vendor debt.' reason, 'Close'::text operation
        FROM purchasing.purchase_orders o WHERE o.status = 1
        AND EXISTS (SELECT 1 FROM purchasing.purchase_order_lines l WHERE l.purchase_order_id = o.id)
        AND NOT EXISTS (SELECT 1 FROM purchasing.purchase_order_lines l WHERE l.purchase_order_id = o.id AND
            ({Outstanding(true)} OR l.quantity > COALESCE((SELECT sum(il.quantity) FROM payables.invoice_lines il
                JOIN payables.invoices i ON i.id = il.invoice_id WHERE il.purchase_order_line_id = l.id AND i.status = 1), 0)))
        """, OrderPage(true), OrderPermission(true), PhysicalReads(true) + InvoiceReads(true));

    private static Spec Invoices(bool purchase, bool posted)
    {
        var schema = Finance(purchase);
        var applications = purchase ? "payment_applications" : "receipt_applications";
        var balance = $"i.total - COALESCE((SELECT sum(a.amount) FROM {schema}.{applications} a WHERE a.invoice_id = i.id), 0)";
        return new(posted ? "open-invoices" : "draft-invoices", posted ? "Settle outstanding invoices · oldest due first" : "Review draft invoices", $"""
            SELECT i.id, i.id resource_id, i.number || ' · ' || i.{(purchase ? "vendor_name" : "customer_name")} label,
                i.{(posted ? "due_date" : "invoice_date")} work_date,
                {(posted ? $"CASE WHEN i.due_date < @today THEN 'Overdue. ' ELSE '' END || ({balance})::text || ' outstanding. Apply posted cash or record payment separately.'" : "'Review the draft before posting. Posting is separate from settlement.'")} reason,
                '{(posted ? "Apply" : "Post")}'::text operation
            FROM {schema}.invoices i WHERE i.status = {(posted ? 1 : 0)} {(posted ? $"AND {balance} > 0" : "")}
            """, purchase ? "/ProcureToPay/Invoices/Details" : "/OrderToCash/Invoices/Details",
            purchase ? "ReadVendorInvoice" : "ReadInvoice", posted ? $"""
            UNION SELECT '{(purchase ? "ReadVendorPayment" : "ReadReceipt")}', a.{(purchase ? "payment_id" : "receipt_id")}
            FROM work w JOIN {schema}.{applications} a ON a.invoice_id = w.resource_id
            """ : "");
    }

    private static Spec Cash(bool purchase, bool posted)
    {
        var schema = Finance(purchase);
        var table = purchase ? "payments" : "receipts";
        var fk = purchase ? "payment_id" : "receipt_id";
        var applications = purchase ? "payment_applications" : "receipt_applications";
        var balance = $"c.amount - COALESCE((SELECT sum(a.amount) FROM {schema}.{applications} a WHERE a.{fk} = c.id), 0)";
        return new(posted ? "unapplied-cash" : "draft-cash", posted ? "Review unapplied posted cash" : purchase ? "Post draft vendor payments" : "Post draft customer receipts", $"""
            SELECT c.id, c.id resource_id, c.number || ' · ' || c.reference label, c.{(purchase ? "payment_date" : "receipt_date")} work_date,
                {(posted ? $"({balance})::text || ' unapplied. Open related invoices to apply cash; order funding is separate.'" : "'Review and post this cash document before application.'")} reason,
                NULL::text operation
            FROM {schema}.{table} c WHERE c.status = {(posted ? 1 : 0)} {(posted ? $"AND {balance} > 0" : "")}
            """, purchase ? "/ProcureToPay/Payments/Details" : "/OrderToCash/Receipts/Details",
            purchase ? "ReadVendorPayment" : "ReadReceipt", posted ? $"""
            UNION SELECT '{(purchase ? "ReadVendorInvoice" : "ReadInvoice")}', a.invoice_id
            FROM work w JOIN {schema}.{applications} a ON a.{fk} = w.resource_id
            """ : "");
    }

    private static string ScheduleReads(bool purchase) => "\n" + $"""
        UNION SELECT 'ReadPlanning', l.item_id FROM work w JOIN {Lines(purchase)} l ON l.id = w.id
        UNION SELECT 'ReadPlanning', s.warehouse_id FROM work w JOIN {SchedulesTable(purchase)} s ON s.{LineFk(purchase)} = w.id
        """;

    private static string InvoiceReads(bool purchase) => "\n" + $"""
        UNION SELECT '{(purchase ? "ReadVendorInvoice" : "ReadInvoice")}', i.id
        FROM work w JOIN {Finance(purchase)}.invoices i ON i.{OrderFk(purchase)} = w.resource_id
        """;

    private static string PhysicalReads(bool purchase) => "\n" + $"""
        UNION SELECT '{(purchase ? "ReadPurchaseReceipt" : "ReadShipment")}', m.{(purchase ? "purchase_receipt_id" : "shipment_id")}
        FROM work w JOIN {Lines(purchase)} l ON l.{OrderFk(purchase)} = w.resource_id
        JOIN {Moved(purchase)} m ON m.{LineFk(purchase)} = l.id
        UNION SELECT 'ReadStock', m.item_id
        FROM work w JOIN {Lines(purchase)} l ON l.{OrderFk(purchase)} = w.resource_id
        JOIN {Moved(purchase)} m ON m.{LineFk(purchase)} = l.id
        UNION SELECT 'ReadStock', m.warehouse_id
        FROM work w JOIN {Lines(purchase)} l ON l.{OrderFk(purchase)} = w.resource_id
        JOIN {Moved(purchase)} m ON m.{LineFk(purchase)} = l.id
        """;
}
