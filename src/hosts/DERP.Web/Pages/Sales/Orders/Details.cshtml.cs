using DERP.Web.Operations;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Customers;
using DERP.Inventory;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Sales.Orders;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Transaction)]
public sealed class DetailsModel(SalesDbContext db, CustomersDbContext partners,
    InventoryDbContext inventory, WebBusinessOperations processes, IOperationAuthorizer authorizer) : WritePageModel
{
    public OrderDocument Document { get; private set; } = null!;
    [BindProperty] public OrderReviewInput Input { get; set; } = new();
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
        var credit = await workflow.CheckOrderCredit(id, ct);
        var submission = history.LastOrDefault(h => h.Outcome == "submitted");
        static string? Reason(string request)
        {
            if (!request.StartsWith('{')) return string.IsNullOrWhiteSpace(request) ? null : request;
            using var document = JsonDocument.Parse(request);
            return document.RootElement.TryGetProperty("reason", out var reason) ? reason.GetString() : null;
        }
        Document = new(id, order.Number, party.Number + " · " + party.Name,
            "/MasterData/Customers/Details", party.Id, order.OrderDate, order.Status.ToString(),
            order.Total,
            "/OrderToCash/Orders/Details", "/Sales/Orders/Details",
            order.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderDocumentLine(l.LineNumber, labels[l.ItemId], l.ItemId, l.Quantity, l.UnitPrice)).ToArray(),
            history.Select(h => new OrderDocumentHistory(h.Operation, h.Outcome, h.Actor, h.At, Reason(h.Request))).ToArray(),
            await workflow.OrderActions(id, ct), order.Version, submission?.Id, submission?.Actor, submission?.At,
            order.CustomerPurchaseOrderNumber, Input,
            lineage.Invoices.Select(i => new OrderDocumentLink("/OrderToCash/Invoices/Details", i.Id, "Customer invoice " + i.Number)).ToArray(),
            ["Subtotal: " + order.Subtotal.ToString("N2"), "Freight: " + order.ShippingAmount.ToString("N2"), "Tax: " + order.TaxAmount.ToString("N2"), 
                "Payment terms: " + credit.TermCode, order.ShipToId is null ? "Ship-to: not selected" : "Ship-to and freight snapshots: review delivery in the process workspace"]);
        return true;
    }

    public async Task<IActionResult> OnPostAsync(Guid id, bool process, CancellationToken ct)
    {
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
