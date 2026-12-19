using DERP.Web.Operations;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Customers;
using DERP.Inventory;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Sales.Orders;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Transaction)]
public sealed class DetailsModel(SalesDbContext db, CustomersDbContext partners,
    InventoryDbContext inventory, WebBusinessOperations processes, IOperationAuthorizer authorizer,
    CustomerAddressOperations addresses, OrderFreightForms freightForms, DERP.EdiIntegration.EdiDocumentOperations edi,
    AvailableToPromiseInquiry availability) : WritePageModel
{
    public OrderDocument Document { get; private set; } = null!;
    public OrderReviewInput Input { get; private set; } = new();
    [BindProperty] public OrderDeliveryInput Delivery { get; set; } = new();
    [TempData] public string? DeliveryConfirmation { get; set; }
    private bool preserveDelivery;
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct) =>
        await Load(id, ct) ? Page() : NotFound();

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadOrder", id, ct)) throw new UnauthorizedAccessException();
        var order = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return false;
        if (!await authorizer.IsAllowed("ReadCustomer", order.CustomerId, ct)) throw new UnauthorizedAccessException();
        var party = await partners.Customers.AsNoTracking().SingleAsync(p => p.Id == order.CustomerId, ct);
        var itemIds = order.Lines.Select(l => l.ItemId).Distinct().ToArray();
        foreach (var itemId in itemIds)
            if (!await authorizer.IsAllowed("ReadItem", itemId, ct)) throw new UnauthorizedAccessException();
        var labels = await inventory.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var workflow = await processes.Sales(false, ct);
        var history = await workflow.OrderHistory(id, ct);
        var lineage = await workflow.OrderLineage(id, ct);
        var ediSources = await authorizer.IsAllowed("ReadEdiOrderSources", id, ct)
            ? await edi.ForSalesOrder(id, ct) : [];
        var credit = await workflow.CheckOrderCredit(id, ct);
        var submission = history.LastOrDefault(h => h.Outcome == "submitted");
        static string? Reason(string request)
        {
            if (!request.StartsWith('{')) return string.IsNullOrWhiteSpace(request) ? null : request;
            using var document = JsonDocument.Parse(request);
            return document.RootElement.TryGetProperty("reason", out var reason) ? reason.GetString() : null;
        }
        IReadOnlyDictionary<int, DraftLinePromise> promises = new Dictionary<int, DraftLinePromise>();
        if (order.Status == OrderStatus.Draft && order.Lines.Count > 0)
        {
            try
            {
                promises = await availability.EstimateDraftLines(
                    order.Lines.Select(l => new DraftPromiseLine(l.LineNumber, l.ItemId, l.Quantity)).ToArray(), ct);
            }
            catch (UnauthorizedAccessException)
            {
                // Availability is supplementary; the sales document remains visible to its authorized readers.
            }
        }
        Document = new(id, order.Number, party.Number + " · " + party.Name,
            "/MasterData/Customers/Details", party.Id, order.OrderDate, order.Status.ToString(),
            order.Total,
            "/OrderToCash/Orders/Details", "/Sales/Orders/Details",
            order.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderDocumentLine(l.LineNumber, labels[l.ItemId], l.ItemId, l.Quantity, l.UnitPrice)
                { Promise = promises.GetValueOrDefault(l.LineNumber) }).ToArray(),
            history.Select(h => new OrderDocumentHistory(h.Operation, h.Outcome, h.Actor, h.At, Reason(h.Request))).ToArray(),
            await workflow.OrderActions(id, ct), order.Version, submission?.Id, submission?.Actor, submission?.At,
            order.CustomerPurchaseOrderNumber, Input,
            lineage.Invoices.Select(i => new OrderDocumentLink("/OrderToCash/Invoices/Details", i.Id, "Customer invoice " + i.Number))
                .Concat(ediSources.Select(s => new OrderDocumentLink("/Edi/Transaction", s.TransactionId, "EDI purchase order " + s.BusinessReference))).ToArray(),
            ["Subtotal: " + UsdDisplay.Amount(order.Subtotal), "Freight: " + UsdDisplay.Amount(order.ShippingAmount), "Tax: " + UsdDisplay.Amount(order.TaxAmount),
                "Payment terms: " + credit.TermCode]);
        var canReadAddresses = await authorizer.IsAllowed("ReadCustomerAddresses", order.CustomerId, ct);
        var deliveryAddresses = canReadAddresses ? await addresses.List(order.CustomerId, ct) : new CustomerAddresses([], []);
        if (!preserveDelivery)
        {
            Delivery.ShipToId = order.ShipToId ?? Guid.Empty;
            Delivery.BillToId = order.BillToId;
        }
        var editable = order.Status == OrderStatus.Draft && order.Lines.Count > 0;
        var canEditDelivery = editable && canReadAddresses && await authorizer.IsAllowed("QuoteOrderFreight", id, ct);
        if (canEditDelivery)
            await freightForms.Load(workflow, order, Delivery, preserveDelivery, ct);
        Document = Document with { Delivery = new(order, Delivery, deliveryAddresses, canEditDelivery,
            editable && order.ShipToId is not null && order.TaxRequired
                && await authorizer.IsAllowed("CalculateOrderTax", id, ct), DeliveryConfirmation) };
        if (order.Status == OrderStatus.Draft && await CanAddLines(id, ct))
        {
            var choices = await inventory.Items.AsNoTracking().OrderBy(i => i.Number)
                .Select(i => new { i.Id, Label = i.Number + " · " + i.Name }).ToListAsync(ct);
            var available = new List<SelectListItem>();
            foreach (var item in choices)
                if (await authorizer.IsAllowed("ReadItem", item.Id, ct))
                    available.Add(new(item.Label, item.Id.ToString()));
            Document = Document with
            {
                LineItems = available,
                Line = new() { CommandId = Guid.NewGuid(), Quantity = 1 }
            };
        }
        return true;
    }

    private async Task<bool> CanAddLines(Guid id, CancellationToken ct) =>
        await authorizer.IsAllowed("AddOrderLine", id, ct)
        && await authorizer.IsAllowed("ReadItem", Guid.Empty, ct);

    public async Task<IActionResult> OnPostAddLineAsync(Guid id, [Bind(Prefix = "Line")] SalesOrderLineInput line, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!await CanAddLines(id, ct)
            || (line.ItemId is { } itemId && !await authorizer.IsAllowed("ReadItem", itemId, ct)))
            return StatusCode(StatusCodes.Status403Forbidden);

        Document = Document with { Line = line, AddingLine = true };
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (line.CommandId == Guid.Empty) throw new ArgumentException("Reload the add line form.");
            var workflow = await processes.Sales(false, ct);
            await workflow.AddOrderLine(line.CommandId, id, line.ItemId!.Value, line.Quantity!.Value, line.Price, ct);
        });
        return saved ? RedirectToPage(null, null, new { id }, "order-lines") : Page();
    }

    public Task<IActionResult> OnPostDeliveryAsync(Guid id, CancellationToken ct) => SaveDelivery(id, false, ct);
    public Task<IActionResult> OnPostCalculateAsync(Guid id, CancellationToken ct) => SaveDelivery(id, true, ct);

    private async Task<IActionResult> SaveDelivery(Guid id, bool calculate, CancellationToken ct)
    {
        preserveDelivery = !calculate;
        if (!await Load(id, ct)) return NotFound();
        if (!await authorizer.IsAllowed(calculate ? "CalculateOrderTax" : "QuoteOrderFreight", id, ct))
            return StatusCode(StatusCodes.Status403Forbidden);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            var workflow = await processes.Sales(false, ct);
            if (calculate)
            {
                if (Delivery.TaxCommandId == Guid.Empty || !Request.Form.ContainsKey("Delivery.TaxCommandId"))
                    throw new ArgumentException("Reload the tax form.");
                try { await workflow.CalculateOrderTax(Delivery.TaxCommandId, id, ct); }
                catch (DERP.Tax.TaxProviderException ex)
                {
                    throw new InvalidOperationException("Tax provider failed; no new calculation was applied. Check provider configuration and retry.", ex);
                }
            }
            else
            {
                if (Delivery.DeliveryCommandId == Guid.Empty || !Request.Form.ContainsKey("Delivery.DeliveryCommandId"))
                    throw new ArgumentException("Reload the delivery form.");
                await OrderFreightForms.Save(workflow, id, Delivery, ct);
            }
        });
        if (saved)
        {
            DeliveryConfirmation = calculate ? "Tax calculated for this order." : "Delivery and freight saved. Recalculate tax after changes.";
            return RedirectToPage(null, null, new { id }, "order-delivery");
        }
        await Load(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, bool process, [Bind(Prefix = "Input")] OrderReviewInput input, CancellationToken ct)
    {
        Input = input;
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the action form.");
            var workflow = await processes.Sales(false, ct);
            // Review commands enforce the version and submission identity inside their transaction.
            switch (Input.Action)
            {
                case "Approve": await workflow.ApproveOrder(Input.CommandId, id, Input.ExpectedVersion, Input.SubmissionId, ct); break;
                case "Return": await workflow.ReturnOrder(Input.CommandId, id, Input.ExpectedVersion, Input.SubmissionId, Input.Reason ?? "", ct); break;
                case "Withdraw": await workflow.WithdrawOrder(Input.CommandId, id, Input.ExpectedVersion, Input.SubmissionId, ct); break;
                case "Submit":
                    var submitted = await workflow.SubmitOrder(Input.CommandId, id, Input.ExpectedVersion, ct);
                    if (submitted.Outcome != "submitted") throw new DERP.Abstractions.OperationBlockedException("SubmitOrder", submitted.Evaluation());
                    break;
                case "Revise": await workflow.ReviseOrder(Input.CommandId, id, Input.ExpectedVersion, ct); break;
                case "Cancel": await workflow.CancelOrder(Input.CommandId, id, Input.Reason ?? "", Input.ExpectedVersion, ct); break;
                default: throw new ArgumentException("Unknown order action.");
            }
        });
        if (saved) return process ? RedirectToPage(Document.ProcessPage, new { id }) : RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
}
