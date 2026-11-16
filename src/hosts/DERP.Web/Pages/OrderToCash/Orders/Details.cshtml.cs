using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.OrderToCash;
using DERP.Customers;
using DERP.Inventory;
using DERP.Locations;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Orders;
public sealed class DetailsModel(SalesDbContext db, CustomersDbContext partners, InventoryDbContext items,
    LocationsDbContext locations, DERP.Stock.StockDbContext stock, WebProcesses processes, TimeProvider clock,
    CustomerAddressOperations addresses, DERP.PaymentTerms.PaymentTermOperations paymentTerms, OrderFreightForms freightForms,
    DERP.Planning.AvailableToPromiseInquiry availability) : WritePageModel
{
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? operation == "ShipOrder"
            ? ShipmentFailure.Describe(decision, Order.OrderDate, Input.Date, Order.Status, Credit.Prepay)
            : Finance.Action is not null ? OrderFinanceFailure.Describe(operation, decision) : null
        : null;
    public SalesOrder Order { get; private set; } = null!;
    public string PartnerName { get; private set; } = "";
    public IReadOnlyList<DERP.PaymentTerms.PaymentTerm> PaymentTerms { get; private set; } = [];
    [BindProperty] public OrderDeliveryInput Delivery { get; set; } = new();
    public OrderFreightHistory? FreightHistory { get; private set; }
    public CustomerAddresses DeliveryAddresses { get; private set; } = new([], []);
    public string? ShipToCode { get; private set; }
    public string? BillToCode { get; private set; }
    public bool DeliverySaved => Order.ShipToId is not null;
    public bool TaxCurrent => Order.CurrentTaxCalculationId is not null;
    public bool HasLines => Order.Lines.Count > 0;
    public bool CanEditDelivery => Order.Status == OrderStatus.Draft && HasLines;
    public bool CanCalculateTax => CanEditDelivery && DeliverySaved && Order.TaxRequired;
    public bool LogisticsReady => Order.Status == OrderStatus.Accepted && Credit.ReleaseAllowed;
    public bool ShowLogistics => LogisticsReady || Fulfillment.Shipments.Count > 0;
    public bool BillingWorkspace => Finance.Action is "PostInvoice" or "CancelInvoice" or "ApplyCash"
        || (Finance.Action is null && Fulfillment.Progress == "FullyShipped");
    public bool ShowBillingHandoff => Order.Status == OrderStatus.Accepted
        && (BillingWorkspace || SelectedOperation.Action == "PrepareInvoice");
    public bool ShowFulfillmentHandoff => LogisticsReady && Finance.Action is null
        && SelectedOperation.Action is ("Schedule" or "Ship")
        && Fulfillment.Lines.Any(line => line.Remaining > 0);
    public bool LogisticsOperationBlocked => Input.Action is ("Schedule" or "Ship") && !LogisticsReady;
    public bool ShowOperationForm => !LogisticsOperationBlocked
        && !(Order.Status == OrderStatus.Accepted && !Credit.ReleaseAllowed && Input.Action == "Submit");
    public string LogisticsBlocker => Order.Status == OrderStatus.Accepted
        ? "Resolve the funding or credit hold before scheduling or shipping. Review Payment and terms above."
        : "Accept the order and satisfy its funding or credit requirements before scheduling or shipping.";
    public IReadOnlyList<OperationForm> AvailableOperationForms => OperationForms
        .Where(form => LogisticsReady || form.Action is not ("Schedule" or "Ship")).ToArray();
    public string? DeliveryAttempt { get; private set; }
    public IReadOnlyList<SalesOrderTax> CurrentTaxes { get; private set; } = [];
    [TempData] public string? DeliveryConfirmation { get; set; }
    public IReadOnlyList<OrderCashRow> UnassignedPayments => FinanceSnapshot.Cash.Where(c => c.CanAssign).ToArray();
    public OrderFinanceSnapshot FinanceSnapshot { get; private set; } = new([], [], false, false);
    [BindProperty] public OrderFinanceInput Finance { get; set; } = new();
    [TempData] public string? Confirmation { get; set; }
    public OrderWorkspace Workspace => new(Order.Id, Order.Number, PartnerName, false,
        Order.Status is OrderStatus.Draft or OrderStatus.Accepted, Credit, FinanceSnapshot, Input.Action, Finance);
    public DERP.PaymentTerms.CreditCheck Credit { get; private set; } = null!;
    public sealed record ItemOption(Guid Id, string Number, string Name, decimal StandardPrice, string Unit)
    {
        public DERP.Planning.ItemPromise? Promise { get; init; }
        public string AvailabilityLabel => Promise is not { } p ? "Availability unavailable"
            : $"{p.OnHand:0.####} {Unit} on hand · ATP now {(p.AvailableNow is { } now ? now.ToString("0.####") : "unknown — unscheduled demand")} · {p.OnOrder:0.####} on order"
              + string.Concat(p.Receipts.Select(r => $" · {r.Quantity:0.####} due {r.ExpectedDate?.ToString("yyyy-MM-dd") ?? "not scheduled"}{(r.Usable ? "" : " (excluded from ATP)")}"));
    }
    public IReadOnlyList<ItemOption> Items { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> ItemLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> LocationLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Locations { get; private set; } = [];
    public sealed record LocationStockOption(string Code, string Label, decimal OnHand, string Unit);
    public IReadOnlyDictionary<int, LocationStockOption[]> LineLocations { get; private set; } = new Dictionary<int, LocationStockOption[]>();
    public IReadOnlyList<OperationPreview> Actions { get; private set; } = [];
    public IReadOnlyList<OrderOperation> History { get; private set; } = [];
    public OrderFlow Flow { get; private set; } = null!;
    public OrderFulfillment Fulfillment { get; private set; } = null!;
    [BindProperty] public CommandInput Input { get; set; } = new();
    public static IReadOnlyList<OperationForm> OperationForms { get; } =
    [
        new("Submit", "Submit order", "Check whether the draft can be accepted", "Check the customer, order lines and credit rules before accepting this draft order. Agreed terms are frozen when accepted.", "If accepted, fund PREPAY orders or review credit eligibility before releasing goods. Then plan fulfillment and billing. If rejected, read the decision trace, revise the draft and correct the cause."),
        new("ChangeLine", "Change draft line", "Replace agreed quantity and price", "Choose a draft line and enter its replacement quantity and price. Blank price uses the item standard price; zero means free. The selected price is saved on the line.", "Review the new order total. Recalculate required tax after line changes, then submit when the draft is ready."),
        new("Revise", "Revise rejected order", "Reopen a rejected order for corrections", "Return a rejected order to draft so its agreed lines can be edited.", "Correct the draft lines or customer setup, refresh required tax, and submit again. Revising is not acceptance."),
        new("Cancel", "Cancel order", "Withdraw the order, keeping its history", "Cancel this order without deleting its history. Existing invoices or shipments can block cancellation.", "The order is retained for audit, not fulfillment. If the sale is still needed, start a new draft rather than editing this cancelled order."),
        new("Close", "Close order", "Finish a fully shipped and billed order", "Close a fully shipped and billed order. The graph checks fulfillment and billing before closing.", "Order processing is complete. Unpaid invoices still need settlement; closing an order does not mean the customer has paid."),
        new("Schedule", "Schedule line", "Plan where and when a line is needed", "Set the line’s location and need date. Scheduling changes logistics, not agreed terms, and does not reserve stock.", "For an accepted order, check funding and available stock before shipping. A schedule does not reserve stock or ship goods."),
        new("Ship", "Ship line quantity", "Reduce stock and record goods shipped", "Ship the selected quantity from stock at one location. This records a quantity-only shipment and stock issue, without COGS.", "Review quantities still to ship and prepare any remaining billable quantities. Shipping does not create an invoice or record customer payment."),
        new("AssignPayment", "Assign posted payment to order", "Earmark posted customer cash for this order", "Assign an existing posted customer receipt to this order. This does not charge a card or create a new payment. Never enter card numbers or security codes.", "Recheck the order’s funding and release rules. Assigning cash is not invoice settlement; apply the receipt to a posted invoice separately."),
        new("PrepareInvoice", "Prepare remaining invoice", "Create a draft bill; do not post it yet", "Prepare a draft invoice for all remaining billable quantities. Leave overrides blank to use the customer’s payment terms. This does not post the invoice.", "Open the new invoice, review its quantities, dates, freight and tax, then post it to record what the customer owes.")
    ];
    public OperationForm SelectedOperation => OperationForms.FirstOrDefault(form => form.Action == Input.Action) ?? OperationForms[0];
    public string OperationTitle => !ShowOperationForm || (NextStep.Operation == SelectedOperation.Action && NextStep.Finance is null)
        ? NextStep.Title : SelectedOperation.Label;

    public WorkflowHint NextStep
    {
        get
        {
            if (Order.Status == OrderStatus.Cancelled)
                return new("This order is cancelled", "Keep it as history. Create a new draft if the sale is still needed; cancellation is not an undo of posted stock or accounting.");
            if (Order.Status == OrderStatus.Closed)
                return new("Order processing is complete", "Shipping and billing are complete. Review related invoices for any open balances: closing an order does not settle customer debt.");
            if (Order.Status == OrderStatus.Rejected)
                return new("Read the rejection, then revise", "Inspect the decision trace and correct the cause. Revise returns this order to draft; it does not accept it.", "./Details", Order.Id, "Revise");
            if (Order.Status == OrderStatus.Draft)
            {
                if (Order.Lines.Count == 0)
                    return new("Add the first agreed line", "Use Add a draft line beneath the lines table. An order needs an item, agreed quantity and price before it can be submitted.");
                if (!DeliverySaved)
                    return new("Set delivery addresses and freight", "Choose the ship-to and optional bill-to, then enter the freight charged to the customer, including zero.", "./Details", Order.Id, Fragment: "order-delivery");
                if (Order.TaxRequired && Order.CurrentTaxCalculationId is null)
                    return new("Review delivery and calculate required tax", "Submission needs current tax when tax is required. Set the delivery addresses and freight, then calculate tax after the last line change.", "./Details", Order.Id, Fragment: "order-delivery");
                return new("Review the draft, then submit", "Review Payment and terms after finishing the lines, delivery charges and tax. Submission evaluates acceptance; it does not ship goods, create a bill or collect cash. Accepted commercial terms become frozen.", "./Details", Order.Id, "Submit");
            }
            if (Fulfillment.Progress == "FullyShipped" && Flow.Billing == "FullyInvoiced")
                return new("Consider closing the order", "All quantities are shipped and billed. Closing finishes order processing; customer payment is tracked separately on the invoices.", "./Details", Order.Id, "Close");
            if (Fulfillment.Lines.Any(line => line.Remaining > 0))
            {
                if (Credit.Prepay && !Credit.ReleaseAllowed)
                    return new("Fund the PREPAY order before shipping",
                        "Record, review, post and assign cash in the accounting panel on this page. Assignment earmarks cash; invoice settlement remains separate.",
                        "./Details", Order.Id, Finance: Workspace.SuggestedAction, Fragment: "order-workspace");
                if (!Credit.ReleaseAllowed)
                    return new("Review the credit hold before shipping", "Current exposure exceeds the credit limit. Review customer credit and posted receipts; selecting Ship is not permission to bypass release rules.");
                if (Fulfillment.Lines.Any(line => line.Remaining > 0 && line.Schedule is null))
                    return new("Plan the remaining shipment", "Set a need date and location for each outstanding line. A schedule is planning information, not a stock reservation or shipment.", "./Details", Order.Id, "Schedule");
                return new("Ship the remaining quantities when stock is available", "Shipping reduces stock. Billing is separate: quantities can also be invoiced while fulfillment continues, subject to the graph.", "./Details", Order.Id, "Ship");
            }
            if (Flow.Invoices.FirstOrDefault(invoice => invoice.Status == DERP.Receivables.DocumentStatus.Draft) is { } draft)
                return new("Review the prepared invoice", "A draft reserves billable quantities but is not a posted receivable. Review it and post when correct, or cancel it to release the quantities.", "./Details", Order.Id, Finance: "PostInvoice", Fragment: "order-workspace");
            return new("Prepare the remaining bill", "Shipment is complete, but billing is not. Prepare remaining invoice creates a draft; posting it is a separate step.", "./Details", Order.Id, "PrepareInvoice");
        }
    }

    public sealed class CommandInput
    {
        public Guid CommandId { get; set; }
        [Required] public string Action { get; set; } = "Submit";
        [StringLength(50)] public string? ItemNumber { get; set; }
        public int LineNumber { get; set; }
        public Guid? LineId { get; set; }
        public decimal Quantity { get; set; } = 1;
        public decimal? Price { get; set; }
        [StringLength(50)] public string? LocationCode { get; set; }
        [StringLength(100)] public string? FreightProvider { get; set; }
        public DateOnly? Date { get; set; }
        public DateOnly? DueDate { get; set; }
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
        if (operation is null && NextStep.Operation is { } suggested) Input.Action = suggested;
        if (Input.Action == "Ship" && Delivery.Carriers.Any(c => c.IsActive && c.Id == Delivery.CarrierId))
            Input.FreightProvider = Delivery.CarrierId;
        Workspace.Initialize(finance, cashId, invoiceId, today);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        Guid Line() => Input.LineId ?? Order.Lines.SingleOrDefault(l => l.LineNumber == Input.LineNumber)?.Id
            ?? throw new ArgumentException("Select an existing order line number.");
        DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An operation date is required.");
        async Task<Guid> Location()
        {
            var code = DERP.Locations.Location.NormalizeCode(Input.LocationCode ?? "");
            return await locations.Locations.AsNoTracking().Where(l => l.Code == code).Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Location code was not found.");
        }
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the command form.");
            var workflow = await processes.Sales(false, ct);
            switch (Input.Action)
            {
                case "AddLine":
                    var number = Item.NormalizeNumber(Input.ItemNumber ?? "");
                    var itemId = await items.Items.AsNoTracking().Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct)
                        ?? throw new ArgumentException("Item was not found.");
                    await workflow.AddOrderLine(Input.CommandId, id, itemId, Input.Quantity, Input.Price, ct); break;
                case "ChangeLine":
                    await workflow.ChangeOrderLine(Input.CommandId, id, Line(), Input.Quantity, Input.Price, ct); break;
                case "RemoveLine":
                    await workflow.RemoveOrderLine(Input.CommandId, id, Line(), ct); break;
                case "Submit": await workflow.SubmitOrder(Input.CommandId, id, ct); break;
                case "Revise": await workflow.ReviseOrder(Input.CommandId, id, ct); break;
                case "Cancel": await workflow.CancelOrder(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Close": await workflow.CloseOrder(Input.CommandId, id, ct); break;
                case "Schedule":
                    await workflow.ScheduleOrderLine(Input.CommandId, id, Line(), await Location(), Date(), ct); break;
                case "Ship":
                    var carrierName = string.IsNullOrWhiteSpace(Input.FreightProvider) ? null
                        : Delivery.Carriers.SingleOrDefault(c => c.IsActive && c.Id == Input.FreightProvider)?.Name
                            ?? throw new ArgumentException("Choose an active freight carrier from Freight settings.");
                    await workflow.ShipOrder(Input.CommandId, id, Date(),
                        [new ShippingSelection(Line(), await Location(), Input.Quantity)], ct, carrierName); break;
                case "AssignPayment":
                    await workflow.AssignOrderPayment(Input.CommandId, id, Input.PaymentId ?? throw new ArgumentException("Select a posted payment."),
                        Input.PaymentMethod ?? "", ct); break;
                case "PrepareInvoice":
                    var invoice = await workflow.PrepareInvoice(Input.CommandId, id, Date(),
                        Input.DueDate, ct: ct, paymentTermCode: string.IsNullOrWhiteSpace(Input.PaymentTermCode) ? null : Input.PaymentTermCode);
                    InvoiceId = invoice.Id;
                    Confirmation = $"Draft invoice {invoice.Number} saved, not posted to accounting. Review and post this invoice below."; break;
                default: throw new ArgumentException("Unknown order action.");
            }
        });
        if (saved)
        {
            if (InvoiceId is null) Confirmation = Input.Action == "AssignPayment"
                ? "Posted customer receipt assigned to this order. Review the funding status and next responsibility below."
                : "Order action completed.";
            if (Input.Action is "AddLine" or "ChangeLine" or "RemoveLine")
                return RedirectToPage(null, null, new { id }, "add-line-title");
            if (Input.Action is "Schedule" or "Ship")
            {
                var fulfillment = await (await processes.Sales(false, ct)).Fulfillment(id, ct);
                return RedirectToPage(null, null, new { id },
                    fulfillment.Lines.Any(line => line.Remaining > 0) ? "fulfillment-handoff" : "billing-handoff");
            }
            return RedirectToPage(null, null, new { id, finance = InvoiceId is not null ? "PostInvoice" : (string?)null,
                invoiceId = InvoiceId }, "order-workspace");
        }
        await Load(id, ct);
        return Page();
    }

    public Task<IActionResult> OnPostDeliveryAsync(Guid id, CancellationToken ct) => SaveDelivery(id, false, ct);
    public Task<IActionResult> OnPostCalculateAsync(Guid id, CancellationToken ct) => SaveDelivery(id, true, ct);
    private async Task<IActionResult> SaveDelivery(Guid id, bool calculate, CancellationToken ct)
    {
        DeliveryAttempt = calculate ? "Calculate" : "Delivery";
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            var workflow = await processes.Sales(false, ct);
            if (calculate)
            {
                try { await workflow.CalculateOrderTax(Delivery.TaxCommandId, id, ct); }
                catch (DERP.Tax.TaxProviderException ex)
                {
                    throw new InvalidOperationException("Tax provider failed; no new calculation was applied. Check provider configuration and retry.", ex);
                }
            }
            else await OrderFreightForms.Save(workflow, id, Delivery, ct);
        });
        if (saved)
        {
            DeliveryConfirmation = calculate ? "Tax calculated for this order." : "Delivery and freight saved. Recalculate tax after changes.";
            return RedirectToPage(null, null, new { id }, "order-delivery");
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
            var workflow = await processes.Sales(Finance.Action is "PostCash" or "PostInvoice", ct);
            DateOnly Date() => Finance.Date is { } day && day != default ? day
                : throw new ArgumentException("Enter the document/accounting date.");
            switch (Finance.Action)
            {
                case "RecordCash":
                    var recorded = await workflow.RecordReceipt(Finance.DocumentId, Order.CustomerId, Date(),
                        Finance.Amount, Finance.Reference ?? "", id, ct);
                    Finance.CashId = Finance.DocumentId;
                    Confirmation = $"Draft customer receipt {recorded.Number} saved, not posted to accounting. Review and post this document next.";
                    break;
                case "PostCash":
                    var cash = FinanceSnapshot.Cash.SingleOrDefault(c => c.Id == Finance.CashId && c.SourceOrderId == id)
                        ?? throw new ArgumentException("Select a cash document started from this order.");
                    await workflow.PostReceipt(cash.Id, Date(), ct);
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
                        await workflow.PostInvoice(invoice.Id, Date(), ct);
                    else if (Finance.Action == "CancelInvoice")
                        await workflow.CancelDraftInvoice(Finance.CommandId, invoice.Id, Finance.Reason ?? "", ct);
                    else
                    {
                        var payment = FinanceSnapshot.Cash.SingleOrDefault(c => c.Id == Finance.CashId)
                            ?? throw new ArgumentException("Select posted cash for this order’s partner.");
                        await workflow.ApplyReceipt(Finance.CommandId, invoice.Id, payment.Id, Finance.Amount, Date(), ct);
                    }
                    Confirmation = $"Invoice {invoice.Number}: {(Finance.Action == "PostInvoice" ? "posted" : Finance.Action == "CancelInvoice" ? "draft cancelled" : "cash applied")}.";
                    break;
                default: throw new ArgumentException("Unknown finance action.");
            }
        });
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
        Order = (await db.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        PaymentTerms = await paymentTerms.List(ct);
        if (DeliveryAttempt != "Delivery")
        {
            Delivery.ShipToId = Order.ShipToId ?? Guid.Empty;
            Delivery.BillToId = Order.BillToId;
        }
        FreightHistory = await freightForms.Load(await processes.Sales(false, ct), Order, Delivery, DeliveryAttempt == "Delivery", ct);
        PartnerName = await partners.Customers.AsNoTracking().Where(p => p.Id == Order.CustomerId).Select(p => p.Name).SingleAsync(ct);
        DeliveryAddresses = await addresses.List(Order.CustomerId, ct);
        if (Order.ShipToId is not null || Order.BillToId is not null)
        {
            var customerAddresses = DeliveryAddresses;
            ShipToCode = customerAddresses.ShipTos.SingleOrDefault(a => a.Id == Order.ShipToId)?.Code;
            BillToCode = customerAddresses.BillTos.SingleOrDefault(a => a.Id == Order.BillToId)?.Code;
        }
        Items = Order.Status == OrderStatus.Draft
            ? await items.Items.AsNoTracking().OrderBy(i => i.Number)
                .Select(i => new ItemOption(i.Id, i.Number, i.Name, i.StandardPrice, i.StockingUnit)).ToListAsync(ct)
            : [];
        if (Items.Count > 0)
        {
            var promises = await availability.Read(Items.Select(i => i.Id).ToArray(), ct);
            Items = Items.Select(i => i with { Promise = promises[i.Id] }).ToArray();
        }
        var ids = Order.Lines.Select(l => l.ItemId).ToArray();
        ItemLabels = await items.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        LocationLabels = await locations.Locations.AsNoTracking()
            .ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        Locations = await locations.Locations.AsNoTracking().OrderBy(l => l.Code)
            .Select(l => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(
                l.Code + " · " + l.Name + (l.IsActive ? "" : " (inactive)"), l.Code))
            .ToListAsync(ct);
        // Aggregate posted stock in two batches, including both sides of transfers.
        var received = await stock.Movements.AsNoTracking()
            .Where(m => ids.Contains(m.ItemId) && m.DestinationLocationId != null)
            .GroupBy(m => new { m.ItemId, LocationId = m.DestinationLocationId!.Value })
            .Select(g => new { g.Key.ItemId, g.Key.LocationId, Quantity = g.Sum(m => m.Quantity) }).ToListAsync(ct);
        var issued = await stock.Movements.AsNoTracking()
            .Where(m => ids.Contains(m.ItemId) && m.SourceLocationId != null)
            .GroupBy(m => new { m.ItemId, LocationId = m.SourceLocationId!.Value })
            .Select(g => new { g.Key.ItemId, g.Key.LocationId, Quantity = -g.Sum(m => m.Quantity) }).ToListAsync(ct);
        var balances = received.Concat(issued).GroupBy(m => (m.ItemId, m.LocationId))
            .ToDictionary(g => g.Key, g => g.Sum(m => m.Quantity));
        var units = await items.Items.AsNoTracking().Where(i => ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.StockingUnit, ct);
        var locationOptions = await locations.Locations.AsNoTracking().OrderBy(l => l.Code)
            .Select(l => new { l.Id, l.Code, l.Name, l.IsActive }).ToListAsync(ct);
        LineLocations = Order.Lines.ToDictionary(line => line.LineNumber, line => locationOptions
            .Select(l => new LocationStockOption(l.Code, l.Code + " · " + l.Name + (l.IsActive ? "" : " (inactive)"),
                balances.GetValueOrDefault((line.ItemId, l.Id)), units[line.ItemId])).ToArray());
        var workflow = await processes.Sales(false, ct);
        CurrentTaxes = TaxCurrent
            ? (await workflow.TaxHistory(id, ct)).Taxes.Where(t => t.CalculationId == Order.CurrentTaxCalculationId).ToArray()
            : [];
        Credit = await workflow.CheckOrderCredit(id, ct);
        FinanceSnapshot = await workflow.OrderFinance(id, ct);
        Actions = await workflow.OrderActions(id, ct);
        History = await workflow.OrderHistory(id, ct);
        Flow = await workflow.OrderLineage(id, ct);
        Fulfillment = await workflow.Fulfillment(id, ct);
        return true;
    }
}
