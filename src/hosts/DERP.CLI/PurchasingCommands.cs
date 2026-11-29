using System.CommandLine;
using DERP.ProcureToPay;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Purchasing()
    {
        var group = new Command("purchasing", "Purchase orders, immediate goods receiving and receipt-accrual inquiry.");
        var options = new PurchasingCliOptions();
        options.AddTo(group);
        AddDecisionDiscovery(group, PurchasingAccounting.Operations, PurchasingAccounting.OperationGraph);
        var orders = new Command("order", "Draft commercial intent and explicit lifecycle operations.");
        group.Subcommands.Add(orders);
        PurchasingCreditCommands(group, orders, options);

        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var status = new Option<PurchaseOrderStatus?>("--status");
        var list = new Command("list", "List orders by date/UUID.") { limit, offset, status };
        BindPurchasing(list, options, false, async (s, p, ct) =>
        {
            var size = Page(p, limit, offset);
            var query = s.Po.PurchaseOrders.AsNoTracking().AsQueryable();
            if (p.GetValue(status) is { } state) query = query.Where(o => o.Status == state);
            return new(await query.OrderBy(o => o.OrderDate).ThenBy(o => o.Id).Skip(p.GetValue(offset)).Take(size)
                .Select(o => new { o.Id, o.Number, o.VendorId, o.OrderDate, o.Status, o.Version }).ToListAsync(ct));
        });
        orders.Subcommands.Add(list);

        var createId = CallerId();
        var vendor = Required("--vendor", "Vendor public number.");
        var date = Required("--date", "Order date, yyyy-MM-dd.");
        var create = new Command("create", "Create a draft purchase order.") { createId, vendor, date };
        BindPurchasing(create, options, true, async (s, p, ct) => new(await s.Workflow.CreatePurchaseOrder(
            Nonempty(p.GetValue(createId)), await s.Vendor(p.GetValue(vendor)!, ct), Date(p.GetValue(date)!), ct)));
        orders.Subcommands.Add(create);

        foreach (var verb in new[] { "show", "lineage", "history", "actions" })
        {
            var id = new Argument<Guid>("order-id");
            var command = new Command(verb, $"Inspect purchase order {verb}; no writes.") { id };
            BindPurchasing(command, options, false, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                return verb switch
                {
                    "show" => new(order),
                    "lineage" => new(await s.Workflow.OrderLineage(order.Id, ct)),
                    "history" => new(await s.Workflow.OrderHistory(order.Id, ct)),
                    _ => new(await s.Workflow.OrderActions(order.Id, ct))
                };
            });
            orders.Subcommands.Add(command);
        }

        foreach (var verb in new[] { "add-line", "change-line" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var item = Required("--item", "Item public number.");
            var line = CallerId("--line");
            var quantity = Required("--quantity", "Positive quantity in the item's stocking unit.");
            var cost = Required("--unit-cost", "Agreed unit cost, not item standard selling price.");
            var command = new Command(verb, "Edit draft purchase order lines.") { id, commandId, quantity, cost };
            if (verb == "add-line") command.Options.Add(item); else command.Options.Add(line);
            BindPurchasing(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var operation = verb == "add-line"
                    ? await s.Workflow.AddPurchaseOrderLine(Nonempty(p.GetValue(commandId)), order.Id,
                        await s.Item(p.GetValue(item)!, ct), Amount(p.GetValue(quantity)), Amount(p.GetValue(cost)), ct)
                    : await s.Workflow.ChangePurchaseOrderLine(Nonempty(p.GetValue(commandId)), order.Id,
                        Nonempty(p.GetValue(line)), Amount(p.GetValue(quantity)), Amount(p.GetValue(cost)), ct);
                return new(operation);
            });
            orders.Subcommands.Add(command);
        }


        foreach (var verb in new[] { "approve", "return", "withdraw" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var version = CallerId("--version");
            var submission = CallerId("--submission");
            var reason = Required("--reason", "Reason for returning the submitted order, up to 1000 characters.");
            var command = new Command(verb, "Review an exact pending submission. Self-approval is allowed.") { id, commandId, version, submission };
            if (verb == "return") command.Options.Add(reason);
            BindPurchasing(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var caller = Nonempty(p.GetValue(commandId));
                var expected = Nonempty(p.GetValue(version));
                var pending = Nonempty(p.GetValue(submission));
                var result = verb switch
                {
                    "approve" => await s.Workflow.ApprovePurchaseOrder(caller, order.Id, expected, pending, ct),
                    "return" => await s.Workflow.ReturnPurchaseOrder(caller, order.Id, expected, pending, p.GetValue(reason)!, ct),
                    _ => await s.Workflow.WithdrawPurchaseOrder(caller, order.Id, expected, pending, ct)
                };
                return new(result);
            });
            orders.Subcommands.Add(command);
        }

        foreach (var verb in new[] { "submit", "revise", "cancel", "close" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var reason = Required("--reason", "Cancellation reason, up to 1000 characters.");
            var command = new Command(verb, $"{verb} a purchase order through its decision graph.") { id, commandId };
            if (verb == "cancel") command.Options.Add(reason);
            BindPurchasing(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var caller = Nonempty(p.GetValue(commandId));
                var operation = verb switch
                {
                    "submit" => await s.Workflow.SubmitPurchaseOrder(caller, order.Id, ct),
                    "revise" => await s.Workflow.RevisePurchaseOrder(caller, order.Id, ct),
                    "cancel" => await s.Workflow.CancelPurchaseOrder(caller, order.Id, p.GetValue(reason)!, ct),
                    _ => await s.Workflow.ClosePurchaseOrder(caller, order.Id, ct)
                };
                return new(operation, operation.Outcome == "rejected" ? 2 : 0);
            });
            orders.Subcommands.Add(command);
        }

        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("order-id");
            var receiptId = CallerId();
            var accountingDate = Required("--date", "Receipt accounting/stock date, yyyy-MM-dd.");
            var file = Required("--file", "JSON receiving-selection array; '-' reads stdin.");
            var command = new Command(preview ? "preview-receive" : "receive",
                preview ? "Explain receiving without posting or reserving." : "Immediately post goods, Stock movements and the accrual journal atomically.") { id, accountingDate, file };
            if (!preview) command.Options.Add(receiptId);
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var selected = await ReceivingLines(s, p.GetValue(file)!, ct);
                var when = Date(p.GetValue(accountingDate)!);
                return preview ? PreviewResult(await s.Workflow.ExplainReceiving(order.Id, when, selected, ct))
                    : new(await s.Workflow.ReceivePurchaseOrder(Nonempty(p.GetValue(receiptId)), order.Id, when, selected, ct));
            }, accounts: true);
            orders.Subcommands.Add(command);
        }

        var receiptGroup = new Command("receipt", "Immutable posted purchase receipts.");
        var receiptLookup = new Argument<Guid>("receipt-id");
        var showReceipt = new Command("show", "Show retained receipt lines, Stock movement IDs and accrual journal.") { receiptLookup };
        BindPurchasing(showReceipt, options, false, async (s, p, ct) => new(
            await s.Po.Receipts.AsNoTracking().Include(r => r.Lines).ThenInclude(l => l.Bins).SingleOrDefaultAsync(r => r.Id == Nonempty(p.GetValue(receiptLookup)), ct)
            ?? throw new KeyNotFoundException("Purchase receipt was not found.")));
        receiptGroup.Subcommands.Add(showReceipt);
        group.Subcommands.Add(receiptGroup);

        foreach (var verb in new[] { "received-not-invoiced", "reconcile-receiving" })
        {
            var asOf = Required("--as-of", "Inclusive accounting date, yyyy-MM-dd.");
            var report = new Command(verb, "As-of receipt accrual inquiry; not full inventory valuation.") { asOf };
            BindPurchasing(report, options, false, async (s, p, ct) => verb == "received-not-invoiced"
                ? new(await s.Workflow.ReceivedNotInvoiced(Date(p.GetValue(asOf)!), ct))
                : new(await s.Workflow.ReconcileReceiving(Date(p.GetValue(asOf)!), ct)), accounts: verb == "reconcile-receiving");
            group.Subcommands.Add(report);
        }
        AddPurchasingPlanning(group, orders, options);
        return group;
    }
}
