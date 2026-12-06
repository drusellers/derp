using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Purchasing;
using DERP.ProcureToPay;
using DERP.Vendors;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Orders;
public sealed class DetailsModel(PurchasingDbContext db, VendorsDbContext partners, InventoryDbContext items,
    WarehouseDbContext warehouses, WebBusinessOperations processes, TimeProvider clock,
    DERP.PaymentTerms.PaymentTermOperations paymentTerms, DERP.EdiIntegration.PartnerOperations edi,
    IOperationAuthorizer authorizer) : WritePageModel
{
    public PurchaseOrder Order { get; private set; } = null!;
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? Finance.Action is not null ? OrderFinanceFailure.Describe(operation, decision)
            : PurchaseOrderFailure.Describe(operation, decision, Order.Id, Order.VendorId, Order.Status, Credit.Prepay, UnassignedPayments.Count > 0)
        : null;
    public string PartnerName { get; private set; } = "";
    public string VendorNumber { get; private set; } = "";
    public DERP.EdiIntegration.PartnerEnrollment? EdiPartner { get; private set; }
    public string? EdiBlocker => EdiPartner is null ? null
        : DERP.EdiIntegration.Demo850.Blocker(EdiPartner.Profile(), EdiPartner.IsActive)
            ?? (Order.Lines.Count == 0 ? "Add at least one purchase order line before previewing." : null);
    public bool LogisticsReady => Order.Status == PurchaseOrderStatus.Accepted && Credit.ReleaseAllowed;
    public bool BillingWorkspace => Finance.Action is "PostInvoice" or "CancelInvoice" or "ApplyCash"
        || (Finance.Action is null && Flow.Receiving == "FullyReceived");
    public bool ShowReceivingHandoff => LogisticsReady && Finance.Action is null
        && SelectedOperation.Action is ("Schedule" or "Receive")
        && Flow.Lines.Any(line => line.Received < line.Ordered);
    public bool ShowBillingHandoff => Order.Status == PurchaseOrderStatus.Accepted
        && (BillingWorkspace || SelectedOperation.Action == "PrepareInvoice");
    public IReadOnlyList<DERP.PaymentTerms.PaymentTerm> PaymentTerms { get; private set; } = [];
    public IReadOnlyList<OrderCashRow> UnassignedPayments => FinanceSnapshot.Cash.Where(c => c.CanAssign).ToArray();
    public OrderFinanceSnapshot FinanceSnapshot { get; private set; } = new([], [], false, false);
    [BindProperty] public OrderFinanceInput Finance { get; set; } = new();
    [TempData] public string? Confirmation { get; set; }
    [TempData] public string? LineConfirmation { get; set; }
    public OrderWorkspace Workspace => new(Order.Id, Order.Number, PartnerName, true,
        Order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Accepted or PurchaseOrderStatus.PendingApproval, Credit, FinanceSnapshot, Input.Action, Finance);
    public DERP.PaymentTerms.CreditCheck Credit { get; private set; } = null!;
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Warehouses { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> WarehouseLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> ItemLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyList<SupplierItemInfo> SupplierItems { get; private set; } = [];
    public IReadOnlyList<OperationPreview> Actions { get; private set; } = [];
    public IReadOnlyList<PurchaseOperation> History { get; private set; } = [];
    public PurchaseFlow Flow { get; private set; } = null!;
    public HashSet<Guid> ReadableMovements { get; } = [];
    public IReadOnlyList<PurchaseLineSchedule> Schedules { get; private set; } = [];
    public OperationPreview? SchedulePreview { get; private set; }
    [BindProperty] public CommandInput Input { get; set; } = new();
    public static IReadOnlyList<OperationForm> OperationForms { get; } =
    [
        new("Submit", "Submit for approval", "Freeze the draft for explicit review", "Review agreed lines, delivery, terms and total. Submission checks current business rules and waits for a reviewer; it does not accept the order.", "Review the submitted order and approve it or return it for changes. Self-approval is allowed in this learning app."),
        new("ChangeLine", "Change draft line", "Replace agreed quantity and purchase cost", "Choose a draft line; its current agreed quantity and cost are prefilled. Keep the cost to preserve it, or clear it to use the current supplier price. Zero means free; item selling price is never used.", "Review the new total and resubmit when ready. Purchase cost is independent of the item’s selling price."),
        new("Revise", "Revise rejected order", "Reopen a rejected purchase order", "Return a rejected purchase order to draft so its agreed lines can be edited.", "Correct the draft lines or vendor setup and submit again. Revising does not accept the order."),
        new("Cancel", "Cancel purchase order", "Withdraw the commitment, keeping its history", "Cancel this order without deleting its history. Existing receipts or invoices can block cancellation.", "This order remains for audit. Create a new draft if the purchase is still needed; cancellation does not reverse posted receipts or invoices."),
        new("Close", "Close purchase order", "Finish a fully received and invoiced order", "Close a fully received and invoiced order. The graph rechecks receiving and billing.", "Purchasing is complete for this order. Vendor invoices may still need payment application; closing is not settlement."),
        new("PreviewSchedule", "Preview line schedule", "Check a proposed schedule without saving", "Evaluate the proposed warehouse and expected date without changing the schedule. This is advisory; scheduling rechecks the rules.", "Read the checks, adjust the inputs if needed, then choose Schedule line to save. A preview is not a reservation or approval."),
        new("Schedule", "Schedule line", "Plan where and when goods are expected", "Set the receiving warehouse and expected date. Scheduling changes logistics, not agreed terms.", "For an accepted order, check funding and record physical receipt when goods arrive. Scheduling neither adds stock nor posts a journal."),
        new("Receive", "Receive line quantity", "Add stock and record receipt accrual", "Receive the selected quantity into stock and post the receipt-accrual GL journal atomically.", "Match the vendor’s invoice to received quantities using Prepare remaining invoice. Receipt accrual records goods received before the vendor bill is posted."),
        new("AssignPayment", "Assign posted payment to order", "Earmark a posted vendor payment", "Assign an existing posted vendor payment to this order. This does not charge a card or create a payment.", "Recheck funding before receiving. Assignment is not invoice settlement; apply the posted payment to the vendor invoice separately."),
        new("PrepareInvoice", "Receive vendor invoice", "Capture the vendor’s bill for received goods", "Match all remaining received quantities at their retained cost. Enter the vendor’s invoice number, actual freight and nonrecoverable tax from this bill. Explicit zero means no charge; dates otherwise use payment terms.", "Review the vendor invoice and post it to move receipt accrual into accounts payable. Apply a posted vendor payment separately.")
    ];
    public OperationForm SelectedOperation => OperationForms.FirstOrDefault(form => form.Action == Input.Action) ?? OperationForms[0];
    public string OperationTitle => NextStep.Operation == SelectedOperation.Action && NextStep.Finance is null
        ? NextStep.Title : SelectedOperation.Label;
    public IReadOnlyDictionary<string, OperationAvailability> ActionAvailability { get; private set; } = new Dictionary<string, OperationAvailability>();
    public OperationAvailability SelectedAvailability => ActionAvailability[SelectedOperation.Action];

    public WorkflowHint EmptyRecordNextStep(string action)
    {
        if (ActionAvailability[action].Available)
            return new(action == "Receive" ? "Record goods received" : "Prepare the vendor invoice",
                ActionAvailability[action].Summary, "./Details", Order.Id, action);
        if (Order.Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Closed)
            return new("Review purchase orders", "No further receipt or invoice actions are available on this order.", "./Index");
        if (Order.Status == PurchaseOrderStatus.Draft && Order.Lines.Count == 0)
            return new("Add a draft line", "Add agreed purchase lines, then submit the draft before receiving goods.", "./Details", Order.Id);
        if (Order.Status == PurchaseOrderStatus.Accepted && !Credit.ReleaseAllowed && !Credit.Prepay)
            return new("Review vendor financial settings", "Resolve the credit hold before receiving goods.",
                "/MasterData/Vendors/FinancialSettings", Order.VendorId);
        return NextStep;
    }

    public WorkflowHint NextStep
    {
        get
        {
            if (Order.Status == PurchaseOrderStatus.PendingApproval)
                return new("Review the submitted order", "Approval is a separate decision. Review the agreed content above, then approve or return it for changes.", "./Details", Order.Id, Fragment: "order-approval");
            if (Order.Status == PurchaseOrderStatus.Cancelled)
                return new("This purchase order is cancelled", "Keep it as history. Create a new draft if the purchase is still needed; cancellation cannot reverse posted receipts or invoices.");
            if (Order.Status == PurchaseOrderStatus.Closed)
                return new("Purchasing is complete for this order", "Receiving and invoicing are complete. Vendor invoices may still have open balances; closing the order does not pay the vendor.");
            if (Order.Status == PurchaseOrderStatus.Rejected)
                return new("Read the rejection, then revise", "Inspect the decision trace, revise the order to draft and correct the cause. Revising is not acceptance.", "./Details", Order.Id, "Revise");
            if (Order.Status == PurchaseOrderStatus.Draft)
                return Order.Lines.Count == 0
                    ? new("Add the first agreed purchase line", "Use Add a draft line beneath the lines table. Enter the vendor’s agreed quantity and unit cost; the item’s selling price is not a purchase cost.")
                    : new("Review the draft, then submit", "Submission evaluates the vendor, lines and credit rules. It does not receive goods, create an invoice or send payment.", "./Details", Order.Id, "Submit");
            if (Flow.Receiving == "FullyReceived" && Flow.Billing == "FullyInvoiced")
                return new("Consider closing the purchase order", "All quantities are received and invoiced. Closing completes purchasing, but payment application remains separate.", "./Details", Order.Id, "Close");
            if (Flow.Lines.Any(line => line.Received < line.Ordered))
            {
                if (Credit.Prepay && !Credit.ReleaseAllowed)
                    return new("Fund the PREPAY order before receiving",
                        "Record, review, post and assign cash in the accounting panel on this page. Assignment earmarks cash; invoice settlement remains separate.",
                        "./Details", Order.Id, Input.Action, Finance: Workspace.SuggestedAction, Fragment: "order-workspace");
                if (!Credit.ReleaseAllowed)
                    return new("Review the credit hold before receiving", "Current exposure exceeds the vendor credit limit. Review the financial setup and posted payments; a suggested action cannot bypass release rules.");
                if (Flow.Lines.Any(line => line.Received < line.Ordered && !Schedules.Any(schedule => schedule.PurchaseOrderLineId == line.OrderLineId)))
                    return new("Plan the remaining receipt", "Set the expected date and warehouse for outstanding lines. A schedule neither adds stock nor posts a receipt-accrual journal.", "./Details", Order.Id, "Schedule");
                return new("Receive goods when they arrive", "Receiving adds stock and receipt accrual. Already received quantities can be invoiced while other quantities are still due.", "./Details", Order.Id, "Receive");
            }
            if (Flow.Invoices.FirstOrDefault(link => link.Invoice.Status == DERP.Payables.DocumentStatus.Draft) is { } draft)
                return new("Review the matched vendor invoice", "The draft reserves received quantities. Post it when correct to move receipt accrual into accounts payable; payment is a separate step.", "./Details", Order.Id, Finance: "PostInvoice", Fragment: "order-workspace");
            return new("Receive the vendor’s invoice", "Goods are received but not fully invoiced. Prepare a draft matched to the remaining received quantities, then review and post it.", "./Details", Order.Id, "PrepareInvoice");
        }
    }

    public sealed class CommandInput
    {
        public Guid CommandId { get; set; }
        [Required] public string Action { get; set; } = "Submit";
        [StringLength(50)] public string? ItemNumber { get; set; }
        public int LineNumber { get; set; }
        public decimal Quantity { get; set; } = 1;
        public decimal? Price { get; set; }
        [StringLength(50)] public string? WarehouseCode { get; set; }
        public DateOnly? Date { get; set; }
        public DateOnly? DueDate { get; set; }
        public decimal FreightAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public Guid? PaymentId { get; set; }
        [StringLength(50)] public string? PaymentMethod { get; set; }
        [StringLength(50)] public string? PaymentTermCode { get; set; }
        [StringLength(200)] public string? VendorInvoiceNumber { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct, string? operation = null, string? finance = null, Guid? cashId = null, Guid? invoiceId = null)
    {
        if (finance is not null && !OrderWorkspace.Actions.Contains(finance)) return BadRequest();
        if (operation is not null && !OperationForms.Any(form => form.Action == operation)) return BadRequest();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        Input = new() { CommandId = Guid.NewGuid(), Date = today, Action = operation ?? "Submit" };
        if (!await Load(id, ct)) return NotFound();
        if (operation is null)
            Input.Action = NextStep.Operation is { } suggested && ActionAvailability[suggested].Available
                ? suggested
                : new[] { "Submit", "Revise", "AssignPayment", "Schedule", "Receive", "PrepareInvoice", "Close", "PreviewSchedule", "ChangeLine" }
                    .FirstOrDefault(action => ActionAvailability[action].Available) ?? "Submit";
        if (Input.Action == "ChangeLine" && Order.Lines.OrderBy(l => l.LineNumber).FirstOrDefault() is { } line)
        {
            Input.LineNumber = line.LineNumber; Input.Quantity = line.Quantity; Input.Price = line.UnitCost;
        }
        Workspace.Initialize(finance, cashId, invoiceId, today);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        if (Input.Action == "Receive") return RedirectToPage("/Warehouse/Receive", new { id });
        Guid Line() => Order.Lines.SingleOrDefault(l => l.LineNumber == Input.LineNumber)?.Id
            ?? throw new ArgumentException("Select an existing order line number.");
        DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An operation date is required.");
        async Task<Guid> WarehouseFacility()
        {
            var code = DERP.Warehouse.WarehouseFacility.NormalizeCode(Input.WarehouseCode ?? "");
            return await warehouses.Warehouses.AsNoTracking().Where(l => l.Code == code).Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Warehouse code was not found.");
        }
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the command form.");
            var workflow = await processes.Purchasing(Input.Action == "Receive", ct);
            switch (Input.Action)
            {
                case "AddLine":
                    var number = Item.NormalizeNumber(Input.ItemNumber ?? "");
                    var itemId = await items.Items.AsNoTracking().Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct)
                        ?? throw new ArgumentException("Item was not found.");
                    await workflow.AddPurchaseOrderLine(Input.CommandId, id, itemId, Input.Quantity, Input.Price, ct); break;
                case "ChangeLine":
                    await workflow.ChangePurchaseOrderLine(Input.CommandId, id, Line(), Input.Quantity, Input.Price, ct); break;
                case "Submit":
                    var submitted = await workflow.SubmitPurchaseOrder(Input.CommandId, id, ct);
                    if (submitted.Outcome != "submitted") throw new DERP.Abstractions.OperationBlockedException("SubmitPurchaseOrder", submitted.Evaluation());
                    break;
                case "Revise": await workflow.RevisePurchaseOrder(Input.CommandId, id, ct); break;
                case "Cancel": await workflow.CancelPurchaseOrder(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Close": await workflow.ClosePurchaseOrder(Input.CommandId, id, ct); break;
                case "PreviewSchedule":
                    SchedulePreview = await workflow.ExplainPurchaseOrderLineSchedule(id, Line(), await WarehouseFacility(), Date(), ct); break;
                case "Schedule":
                    await workflow.SchedulePurchaseOrderLine(Input.CommandId, id, Line(), await WarehouseFacility(), Date(), ct); break;
                case "AssignPayment":
                    await workflow.AssignOrderPayment(Input.CommandId, id, Input.PaymentId ?? throw new ArgumentException("Select a posted payment."),
                        Input.PaymentMethod ?? "", ct); break;
                case "PrepareInvoice":
                    var invoice = await workflow.PrepareVendorInvoice(Input.CommandId, id, Input.VendorInvoiceNumber ?? "", Date(),
                        Input.DueDate, ct: ct, paymentTermCode: string.IsNullOrWhiteSpace(Input.PaymentTermCode) ? null : Input.PaymentTermCode,
                        freightAmount: Input.FreightAmount, taxAmount: Input.TaxAmount);
                    InvoiceId = invoice.Id;
                    Confirmation = $"Draft invoice {invoice.Number} saved, not posted to accounting. Review and post this invoice below."; break;
                default: throw new ArgumentException("Unknown order action.");
            }
        });
        if (saved && SchedulePreview is not null) return Page();
        if (saved)
        {
            if (Input.Action is "AddLine" or "ChangeLine" or "Revise")
            {
                LineConfirmation = Input.Action == "AddLine" ? "Draft line added." : "Draft updated.";
                return RedirectToPage(null, null, new { id }, "add-line-title");
            }
            if (InvoiceId is null) Confirmation = "Order action completed.";
            if (Input.Action is "Schedule" or "Receive")
            {
                var workflow = await processes.Purchasing(false, ct);
                var flow = await workflow.OrderLineage(id, ct);
                var credit = await workflow.CheckOrderCredit(id, ct);
                return RedirectToPage(null, null, new { id },
                    !credit.ReleaseAllowed ? "order-workspace"
                        : flow.Lines.Any(line => line.Received < line.Ordered) ? "fulfillment-handoff" : "billing-handoff");
            }
            return RedirectToPage(null, null, new { id, finance = InvoiceId is not null ? "PostInvoice" : (string?)null,
                invoiceId = InvoiceId }, "order-workspace");
        }
        await Load(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostFinanceAsync(Guid id, CancellationToken ct, string? operation = null)
    {
        if (operation is not null && !OperationForms.Any(f => f.Action == operation)) return BadRequest();
        Input.Action = operation ?? "Submit";
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Finance.CommandId == Guid.Empty || Finance.DocumentId == Guid.Empty
                || !Request.Form.ContainsKey("Finance.CommandId") || !Request.Form.ContainsKey("Finance.DocumentId"))
                throw new ArgumentException("Reload the command form.");
            var workflow = await processes.Purchasing(Finance.Action is "PostCash" or "PostInvoice", ct);
            DateOnly Date() => Finance.Date is { } day && day != default ? day
                : throw new ArgumentException("Enter the document/accounting date.");
            switch (Finance.Action)
            {
                case "RecordCash":
                    var recorded = await workflow.RecordVendorPayment(Finance.DocumentId, Order.VendorId, Date(),
                        Finance.Amount, Finance.Reference ?? "", id, ct);
                    Finance.CashId = Finance.DocumentId;
                    Confirmation = $"Draft vendor payment {recorded.Number} saved, not posted to accounting. Review and post this document next.";
                    break;
                case "PostCash":
                    var cash = FinanceSnapshot.Cash.SingleOrDefault(c => c.Id == Finance.CashId && c.SourceOrderId == id)
                        ?? throw new ArgumentException("Select a cash document started from this order.");
                    await workflow.PostVendorPayment(Finance.CommandId, cash.Id, Date(), ct);
                    Confirmation = $"Cash document {cash.Number} posted. Assignment and invoice application are separate.";
                    break;
                case "AssignCash":
                    var fund = FinanceSnapshot.Cash.SingleOrDefault(c => c.Id == Finance.CashId)
                        ?? throw new ArgumentException("Select a posted cash document for this order’s partner.");
                    await workflow.AssignOrderPayment(Finance.CommandId, id, fund.Id, Finance.Method ?? "", ct);
                    Confirmation = $"Cash document {fund.Number} assigned to order {Order.Number}.";
                    break;
                case "PostInvoice":
                case "CancelInvoice":
                case "ApplyCash":
                    var invoice = FinanceSnapshot.Invoices.SingleOrDefault(i => i.Id == Finance.InvoiceId)
                        ?? throw new ArgumentException("Select an invoice belonging to this order.");
                    if (Finance.Action == "PostInvoice")
                        await workflow.PostVendorInvoice(Finance.CommandId, invoice.Id, Date(), ct);
                    else if (Finance.Action == "CancelInvoice")
                        await workflow.CancelDraftVendorInvoice(Finance.CommandId, invoice.Id, Finance.Reason ?? "", ct);
                    else
                    {
                        var payment = FinanceSnapshot.Cash.SingleOrDefault(c => c.Id == Finance.CashId)
                            ?? throw new ArgumentException("Select posted cash for this order’s partner.");
                        await workflow.ApplyVendorPayment(Finance.CommandId, invoice.Id, payment.Id, Finance.Amount, Date(), ct);
                    }
                    Confirmation = $"Invoice {invoice.Number}: {(Finance.Action == "PostInvoice" ? "posted" : Finance.Action == "CancelInvoice" ? "draft cancelled" : "cash applied")}.";
                    break;
                default: throw new ArgumentException("Unknown finance action.");
            }
        });
        if (saved && Finance.Action == "AssignCash")
        {
            var credit = await (await processes.Purchasing(false, ct)).CheckOrderCredit(id, ct);
            return RedirectToPage(null, null, new { id },
                Order.Status == PurchaseOrderStatus.Accepted && credit.ReleaseAllowed
                    && Flow.Lines.Any(line => line.Received < line.Ordered)
                    ? "fulfillment-handoff" : "order-workspace");
        }
        if (saved) return RedirectToPage(null, null, new { id, operation = Input.Action,
            finance = Finance.Action == "RecordCash" ? "PostCash"
                : Finance.Action == "PostCash" && Finance.InvoiceId is not null ? "ApplyCash" : (string?)null,
            cashId = Finance.CashId, invoiceId = Finance.InvoiceId }, "order-workspace");
        await Load(id, ct);
        return Page();
    }

    private Guid? InvoiceId { get; set; }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Order = (await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        PaymentTerms = await paymentTerms.List(ct);
        var vendor = await partners.Vendors.AsNoTracking().Where(p => p.Id == Order.VendorId).Select(p => new { p.Name, p.Number }).SingleAsync(ct);
        PartnerName = vendor.Name; VendorNumber = vendor.Number;
        EdiPartner = await edi.ForVendor(Order.VendorId, ct);
        var ids = Order.Lines.Select(l => l.ItemId).ToArray();
        ItemLabels = await items.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var workflow = await processes.Purchasing(false, ct);
        SupplierItems = Order.Status == PurchaseOrderStatus.Draft ? await workflow.VendorItems(Order.VendorId, 1000, ct: ct) : [];
        Credit = await workflow.CheckOrderCredit(id, ct);
        FinanceSnapshot = await workflow.OrderFinance(id, ct);
        Actions = await workflow.OrderActions(id, ct);
        History = await workflow.OrderHistory(id, ct);
        Flow = await workflow.OrderLineage(id, ct);
        ReadableMovements.Clear();
        foreach (var line in Flow.Receipts.SelectMany(r => r.Lines))
        foreach (var bin in line.Bins)
            if (await authorizer.IsAllowed("ReadStockHistory", bin.StockMovementId, ct)
                && await authorizer.IsAllowed("ReadStock", line.ItemId, ct)
                && await authorizer.IsAllowed("ReadStock", bin.BinId, ct)
                && await authorizer.IsAllowed("ReadStock", line.WarehouseId, ct))
                ReadableMovements.Add(bin.StockMovementId);
        var lineIds = Order.Lines.Select(l => l.Id).ToArray();
        Schedules = await db.LineSchedules.AsNoTracking().Where(s => lineIds.Contains(s.PurchaseOrderLineId)).ToListAsync(ct);
        Warehouses = await warehouses.Warehouses.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Code)
            .Select(l => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(l.Code + " · " + l.Name, l.Code))
            .ToListAsync(ct);
        var warehouseIds = Schedules.Select(s => s.WarehouseId).ToArray();
        WarehouseLabels = await warehouses.Warehouses.AsNoTracking().Where(l => warehouseIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        ActionAvailability = OperationForms.ToDictionary(form => form.Action, form =>
            PurchaseOrderActions.Describe(form.Action, Order.Status, Order.Lines.Count > 0,
                Flow.Lines.Any(line => line.Received < line.Ordered),
                Flow.Lines.Any(line => line.Received > line.ReservedForInvoice + line.Invoiced),
                Credit.ReleaseAllowed, UnassignedPayments.Count > 0,
                Actions.SingleOrDefault(preview => preview.Operation == PurchaseOrderActions.Verb(form.Action))));
        return true;
    }
}
