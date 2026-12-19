using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.ModuleDeclarations;
using DERP.Sales;
using DERP.Receivables;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed partial class SalesAccounting
{
    public Task<OrderOperation> CreateOrder(Guid commandId, Guid orderId, Guid customerId, DateOnly date,
        CancellationToken ct = default) => CreateOrder(commandId, orderId, customerId, date, null, ct);

    public Task<OrderOperation> CreateOrder(Guid commandId, Guid orderId, Guid customerId, DateOnly date,
        string? customerPurchaseOrderNumber, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("CreateOrder", customerId, ct);
        var poNumber = SalesOrder.NormalizeCustomerPurchaseOrderNumber(customerPurchaseOrderNumber);
        var request = poNumber is null ? JsonSerializer.Serialize(new { orderId, customerId, date })
            : JsonSerializer.Serialize(new { orderId, customerId, date, customerPurchaseOrderNumber = poNumber });
        var prior = await Previous(session, commandId, orderId, "CreateOrder", request, ct);
        if (prior is not null) return prior;
        var evaluation = Decide("CreateOrder", ("valid", orderId != Guid.Empty && date != default),
            ("customer", await session.Customers.Customers.AnyAsync(c => c.Id == customerId, ct)));
        var order = new SalesOrder(customerId, date, poNumber) { Id = orderId };
        session.Sales.Add(order);
        await session.Sales.SaveChangesAsync(ct);
        await CaptureTerms(session, order, ct);
        return await Record(session, commandId, orderId, "CreateOrder", request, order.Status, order.Status, evaluation, ct);
    }, ct);

    public Task<OrderOperation> AddOrderLine(Guid commandId, Guid orderId, Guid itemId, decimal quantity,
        decimal? unitPrice = null, CancellationToken ct = default) => Run(async session =>
    {
        const string operation = "AddOrderLine";
        await RequirePermission(operation, orderId, ct);
        // Canonicalize caller intent, not today's default: retries must not reprice the line.
        var request = JsonSerializer.Serialize(new { itemId, Quantity = Normalize(quantity),
            UnitPrice = unitPrice is { } supplied ? Normalize(supplied) : null });
        var prior = await Previous(session, commandId, orderId, operation, request, ct);
        if (prior is not null) return prior;
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var standardPrice = order.Status == OrderStatus.Draft
            ? await session.Inventory.Items.Where(i => i.Id == itemId).Select(i => (decimal?)i.StandardPrice).SingleOrDefaultAsync(ct)
            : null;
        var price = unitPrice ?? standardPrice;
        var evaluation = Decide(operation, ("state", order.Status == OrderStatus.Draft),
            ("item", standardPrice is not null),
            ("values", price is { } value && LineValuesValid(quantity, value)));
        order.AddLine(itemId, quantity, price!.Value);
        await session.Sales.SaveChangesAsync(ct);
        return await Record(session, commandId, orderId, operation, request, order.Status, order.Status, evaluation, ct);
    }, ct);

    public Task<OrderOperation> ChangeOrderLine(Guid commandId, Guid orderId, Guid lineId, decimal quantity,
        decimal? unitPrice = null, CancellationToken ct = default) => Run(async session =>
    {
        const string operation = "ChangeOrderLine";
        await RequirePermission(operation, orderId, ct);
        var request = JsonSerializer.Serialize(new { lineId, Quantity = Normalize(quantity),
            UnitPrice = unitPrice is { } supplied ? Normalize(supplied) : null });
        var prior = await Previous(session, commandId, orderId, operation, request, ct);
        if (prior is not null) return prior;
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var line = order.Lines.SingleOrDefault(l => l.Id == lineId);
        var standardPrice = order.Status == OrderStatus.Draft && line is not null
            ? await session.Inventory.Items.Where(i => i.Id == line.ItemId).Select(i => (decimal?)i.StandardPrice).SingleOrDefaultAsync(ct)
            : null;
        var price = unitPrice ?? standardPrice;
        var evaluation = Decide(operation, ("state", order.Status == OrderStatus.Draft),
            ("line", line is not null), ("item", standardPrice is not null),
            ("values", price is { } value && LineValuesValid(quantity, value)));
        order.ChangeLine(lineId, quantity, price!.Value);
        await session.Sales.SaveChangesAsync(ct);
        return await Record(session, commandId, orderId, operation, request, order.Status, order.Status, evaluation, ct);
    }, ct);

    public Task<OrderOperation> RemoveOrderLine(Guid commandId, Guid orderId, Guid lineId,
        CancellationToken ct = default) => Run(async session =>
    {
        const string operation = "RemoveOrderLine";
        await RequirePermission(operation, orderId, ct);
        var request = JsonSerializer.Serialize(new { lineId });
        var prior = await Previous(session, commandId, orderId, operation, request, ct);
        if (prior is not null) return prior;
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var evaluation = Decide(operation, ("state", order.Status == OrderStatus.Draft),
            ("line", order.Lines.Any(l => l.Id == lineId)),
            ("unreferenced", !await session.Sales.Taxes.AnyAsync(t => t.SalesOrderLineId == lineId, ct)));
        order.RemoveLine(lineId);
        await session.Sales.SaveChangesAsync(ct);
        return await Record(session, commandId, orderId, operation, request, order.Status, order.Status, evaluation, ct);
    }, ct);

    public async Task<OrderOperation> SubmitOrder(Guid commandId, Guid orderId, CancellationToken ct = default)
    {
        using var execution = OperationExecution.BeginOperation(SalesOperationsModule.QualifiedKey, SalesOperationsPublicSurface.SubmitOrder);
        return await OrderCommand(commandId, orderId, "SubmitOrder", "", ct);
    }

    public async Task<OrderOperation> SubmitOrder(Guid commandId, Guid orderId, Guid expectedVersion, CancellationToken ct = default)
    {
        using var execution = OperationExecution.BeginOperation(SalesOperationsModule.QualifiedKey, SalesOperationsPublicSurface.SubmitOrderWithVersion);
        return await OrderCommand(commandId, orderId, "SubmitOrder", JsonSerializer.Serialize(new { expectedVersion }), ct, expectedVersion);
    }
    public Task<OrderOperation> ReviseOrder(Guid commandId, Guid orderId, CancellationToken ct = default) =>
        OrderCommand(commandId, orderId, "ReviseOrder", "", ct);
    public Task<OrderOperation> ReviseOrder(Guid commandId, Guid orderId, Guid expectedVersion, CancellationToken ct = default) =>
        OrderCommand(commandId, orderId, "ReviseOrder", JsonSerializer.Serialize(new { expectedVersion }), ct, expectedVersion);
    public Task<OrderOperation> CancelOrder(Guid commandId, Guid orderId, string reason, CancellationToken ct = default) =>
        OrderCommand(commandId, orderId, "CancelOrder", Reason(reason), ct);
    public Task<OrderOperation> CancelOrder(Guid commandId, Guid orderId, string reason, Guid expectedVersion, CancellationToken ct = default) =>
        OrderCommand(commandId, orderId, "CancelOrder", JsonSerializer.Serialize(new { expectedVersion, reason = Reason(reason) }), ct, expectedVersion);
    public Task<OrderOperation> CloseOrder(Guid commandId, Guid orderId, CancellationToken ct = default) =>
        OrderCommand(commandId, orderId, "CloseOrder", "", ct);

    private Task<OrderOperation> OrderCommand(Guid commandId, Guid orderId, string operation, string request,
        CancellationToken ct, Guid? expectedVersion = null) => Run(async session =>
    {
        // A retry must still be authorized. Denied attempts do not reveal documents or prior command receipts.
        await RequirePermission(operation, orderId, ct);
        await FenceCommand(session, commandId, ct);
        var prior = await Previous(session, commandId, orderId, operation, request, ct);
        if (prior is not null) return prior;
        var order = await LockOrder(session, orderId, ct);
        if (expectedVersion is { } expected && (expected == Guid.Empty || order.Version != expected))
            throw new DbUpdateConcurrencyException("This order changed. Reload before submitting.");
        if (operation == "SubmitOrder" && order.Status == OrderStatus.Draft)
        {
            await FenceCredit(session, order.CustomerId, ct);
            await CaptureTerms(session, order, ct);
        }
        var contentVersion = order.Version;
        var before = order.Status;
        var evaluation = await EvaluateOrder(session, order, operation, true, ct);
        if (evaluation.Outcome == "submitted")
            order.Submit(evaluation.Steps.Single(s => s.Id == "customer_active").State == DecisionState.Passed, true,
                evaluation.Steps.Single(s => s.Id == "credit").State != DecisionState.Failed);
        if (evaluation.Outcome == "revised") order.Revise();
        if (evaluation.Outcome == "cancelled") order.Cancel();
        if (evaluation.Outcome == "closed") order.Close();
        // Touch even unchanged/blocked orders: the history is tied to the version that was evaluated.
        order.Version = Guid.NewGuid();
        session.Sales.Entry(order).Property(o => o.Version).IsModified = true;
        await session.Sales.SaveChangesAsync(ct);
        return await Record(session, commandId, orderId, operation, request, before, order.Status, evaluation, ct,
            operation == "SubmitOrder" && evaluation.Steps.Single(s => s.Id == "credit").State != DecisionState.NotEvaluated
                ? await Credit(session, order, ct) : null, operation == "SubmitOrder" ? contentVersion : null);
    }, ct);

    public Task<OperationPreview> ExplainOrder(Guid orderId, string operation, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var permitted = await authorizer.IsAllowed(operation, orderId, ct);
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), operation,
            await EvaluateOrder(session, order, operation, permitted, ct));
    }, ct);

    private async Task<DecisionEvaluation> EvaluateOrder(AccountingSession session, SalesOrder order,
        string operation, bool permitted, CancellationToken ct)
    {
        if (operation == "PrepareInvoice")
            return (await EvaluatePreparation(session, order, null, permitted, ct)).Evaluation;
        if (operation is "SubmitOrder" or "ApproveOrder")
        {
            var approval = operation == "ApproveOrder";
            var expectedState = approval ? OrderStatus.PendingApproval : OrderStatus.Draft;
            // Do not read customer facts after an authorization/state gate has already failed.
            var active = permitted && order.Status == expectedState
                && await session.Customers.Customers.Where(c => c.Id == order.CustomerId).Select(c => c.IsActive).SingleAsync(ct);
            var credit = !permitted || order.Status != expectedState || !active || order.Lines.Count == 0
                ? null : await Credit(session, order, ct);
            return order.EvaluateSubmission(active, permitted, credit?.CreditAllowed ?? true, approval);
        }
        if (operation is "ReturnOrder" or "WithdrawOrder")
            return ReviewOperationGraph(operation).Evaluate(id => id == "permitted" ? permitted : order.Status == OrderStatus.PendingApproval);
        var graph = OrderGraph(operation);
        var stateValid = operation switch
        {
            "ReviseOrder" => order.Status == OrderStatus.Rejected,
            "CancelOrder" => order.Status is OrderStatus.Draft or OrderStatus.Rejected or OrderStatus.Accepted or OrderStatus.PendingApproval,
            "CloseOrder" => order.Status == OrderStatus.Accepted,
            _ => false
        };
        if (!permitted || !stateValid || operation == "ReviseOrder")
            return graph.Evaluate(id => id == "permitted" ? permitted : stateValid);
        var activeInvoices = await session.Receivables.Invoices.Where(i => i.SalesOrderId == order.Id
            && i.Status != DocumentStatus.Cancelled).Include(i => i.Lines).ToListAsync(ct);
        var allPosted = order.Lines.Count > 0 && !activeInvoices.Any(i => i.Status == DocumentStatus.Draft)
            && order.Lines.All(l => activeInvoices.Where(i => i.Status == DocumentStatus.Posted)
                .SelectMany(i => i.Lines).Where(il => il.SalesOrderLineId == l.Id).Sum(il => il.Quantity) == l.Quantity);
        var shipped = await session.Sales.ShipmentLines.Where(l => session.Sales.Shipments
            .Any(s => s.Id == l.ShipmentId && s.SalesOrderId == order.Id)).ToListAsync(ct);
        var fullyShipped = order.Lines.Count > 0 && order.Lines.All(l => shipped.Where(s => s.SalesOrderLineId == l.Id).Sum(s => s.Quantity) == l.Quantity);
        var outstandingAllocations = await session.Warehouses.OutstandingAllocations().AnyAsync(a => a.OrderId == order.Id, ct);
        return graph.Evaluate(id => id switch
        {
            "permitted" => permitted,
            "state" => stateValid,
            "downstream" => operation == "CancelOrder" ? activeInvoices.Count == 0 : allPosted,
            "fulfillment" => operation == "CancelOrder" ? shipped.Count == 0 : fullyShipped,
            "allocations" => !outstandingAllocations,
            _ => throw new InvalidOperationException("Unknown order decision.")
        });
    }

    public static DecisionGraph OrderGraph(string operation, int? version = null)
    {
        if (operation is "ApproveOrder" or "ReturnOrder" or "WithdrawOrder") return ReviewOperationGraph(operation, version);
        var currentVersion = operation is "SubmitOrder" or "CancelOrder" ? 4 : operation == "CloseOrder" ? 2 : 1;
        var selectedVersion = version ?? currentVersion;
        if (selectedVersion < 1 || selectedVersion > currentVersion) throw new ArgumentException("Unknown sales graph version.", nameof(version));
        if (operation == "SubmitOrder") return selectedVersion switch { 1 => SalesOrder.LegacySubmissionGraph, 2 => SalesOrder.TaxSubmissionGraph, 3 => SalesOrder.CreditSubmissionGraph, _ => SalesOrder.SubmissionGraph };
        var (state, outcome, downstream) = operation switch
        {
            "ReviseOrder" => ("Order is rejected?", "revised", (string?)null),
            "CancelOrder" => (selectedVersion >= 4 ? "Order is draft, pending approval, rejected or accepted?" : "Order is draft, rejected or accepted?", "cancelled", "No draft or posted invoices?"),
            "CloseOrder" => ("Order is accepted?", "closed", "All quantities posted and no draft invoices?"),
            _ => throw new ArgumentException("Unknown order operation.", nameof(operation))
        };
        var nodes = new List<DecisionNode>
        {
            new("permitted", "Actor may perform this operation?", "state", "denied"),
            new("state", state, downstream is null ? outcome : "downstream", "blocked")
        };
        var withFulfillment = selectedVersion >= 2;
        var withAllocations = operation == "CancelOrder" && selectedVersion >= 3;
        if (downstream is not null) nodes.Add(new("downstream", downstream, withFulfillment ? "fulfillment" : outcome, "blocked"));
        if (withFulfillment) nodes.Add(new("fulfillment",
            operation == "CancelOrder" ? "No posted shipments? Corrections require an explicit return workflow." : "All ordered quantities shipped?",
            withAllocations ? "allocations" : outcome, "blocked"));
        if (withAllocations) nodes.Add(new("allocations", "Outstanding bin allocations explicitly released?", outcome, "blocked"));
        return new(operation, selectedVersion, "permitted", nodes.AsReadOnly(), Array.AsReadOnly(new DecisionOutcome[]
        {
            new(outcome, outcome), new("denied", "Permission denied; unchanged"), new("blocked", "Preconditions not satisfied; unchanged")
        }));
    }

    public Task<OrderOperation> CancelDraftInvoice(Guid commandId, Guid invoiceId, string reason,
        CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("CancelDraftInvoice", invoiceId, ct);
        var request = JsonSerializer.Serialize(new { invoiceId, reason = Reason(reason) });
        var invoice = await session.Receivables.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoiceId, ct);
        var prior = await Previous(session, commandId, invoice.SalesOrderId, "CancelDraftInvoice", request, ct);
        if (prior is not null) return prior;
        var evaluation = RequireReady("CancelDraftInvoice", await EvaluateInvoice(session, invoice, "CancelDraftInvoice", true, ct));
        invoice.Cancel(timeProvider.GetUtcNow(), Actor(), reason);
        await session.Receivables.SaveChangesAsync(ct);
        var order = await session.Sales.SalesOrders.SingleAsync(o => o.Id == invoice.SalesOrderId, ct);
        return await Record(session, commandId, order.Id, "CancelDraftInvoice", request, order.Status, order.Status,
            evaluation, ct);
    }, ct);

    public Task<IReadOnlyList<OrderOperation>> OrderHistory(Guid orderId, CancellationToken ct = default) => Run<IReadOnlyList<OrderOperation>>(async session =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var partyId = await session.Sales.SalesOrders.Where(o => o.Id == orderId).Select(o => o.CustomerId).SingleAsync(ct);
        await RequirePermission("ReadCustomerFinancialSettings", partyId, ct);
        return await session.Sales.Operations.AsNoTracking().Where(o => o.SalesOrderId == orderId).OrderBy(o => o.Sequence).ToListAsync(ct);
    }, ct);

    private async Task RequirePermission(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct)) throw new UnauthorizedAccessException($"Permission denied: {operation}.");
    }

    private async Task<OrderOperation?> Previous(AccountingSession session, Guid id, Guid orderId, string operation, string request, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new ArgumentException("A stable caller command UUID is required.");
        var previous = await session.Sales.Operations.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct);
        if (previous is not null && (previous.SalesOrderId != orderId || previous.Operation != operation
            || previous.Request != request || previous.Actor != Actor()))
            throw new InvalidOperationException("Command ID belongs to a different request or actor.");
        return previous;
    }

    private async Task<OrderOperation> Record(AccountingSession session, Guid id, Guid orderId, string operation,
        string request, OrderStatus before, OrderStatus after, DecisionEvaluation evaluation, CancellationToken ct, DERP.PaymentTerms.CreditCheck? credit = null, Guid? submissionContentVersion = null)
    {
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        var schedules = await session.Sales.LineSchedules.AsNoTracking().Where(s => lineIds.Contains(s.SalesOrderLineId))
            .OrderBy(s => s.SalesOrderLineId).ToListAsync(ct);
        var shipments = await session.Sales.Shipments.AsNoTracking().Where(s => s.SalesOrderId == orderId)
            .Include(s => s.Lines).OrderBy(s => s.Id).ToListAsync(ct);
        var funding = await (from f in session.Receivables.OrderFunding.AsNoTracking()
            join r in session.Receivables.Receipts.AsNoTracking() on f.ReceiptId equals r.Id
            where f.OrderId == orderId
            select new { f.Id, f.ReceiptId, f.Method, r.Amount, r.AccountingDate }).ToListAsync(ct);
        var allocations = await session.Warehouses.OutstandingAllocations().Where(a => a.OrderId == orderId).OrderBy(a => a.Id).ToListAsync(ct);
        var evidence = JsonSerializer.Serialize(new
        {
            SubmissionContentVersion = submissionContentVersion,
            Allocations = allocations,
            Credit = credit, Funding = funding,
            order.CustomerId, order.OrderDate, order.CustomerPurchaseOrderNumber, order.ShipToId, order.BillToId, order.ShipToSnapshotJson, order.BillToSnapshotJson,
            order.Subtotal, order.ShippingAmount, order.TaxAmount, order.Total, order.CurrentTaxCalculationId, order.CurrentFreightCalculationId,
            Lines = order.Lines.OrderBy(l => l.LineNumber).Select(l => new { l.Id, l.ItemId, l.Quantity, l.UnitPrice }),
            Schedules = schedules.Select(s => new { s.SalesOrderLineId, s.WarehouseId, s.NeedDate, s.Version }),
            Shipments = shipments.Select(s => new { s.Id, s.ShipmentDate, Lines = s.Lines.Select(l =>
                new { l.Id, l.SalesOrderLineId, l.ItemId, l.WarehouseId, l.BinId, l.Quantity, l.StockMovementId, l.Description, l.StockingUnit }) })
        });
        var record = new OrderOperation(id, orderId, operation, request, Actor(), timeProvider.GetUtcNow(), before, after,
            evaluation, order.Version, evidence);
        session.Sales.Add(record);
        await session.Sales.SaveChangesAsync(ct);
        return record;
    }

    private static string Normalize(decimal value) => value.ToString("G29", System.Globalization.CultureInfo.InvariantCulture);

    private static bool LineValuesValid(decimal quantity, decimal price) => quantity > 0 && quantity <= 999999999999999.9999m
        && price >= 0 && price <= 999999999999999.9999m && decimal.Round(quantity, 4) == quantity && decimal.Round(price, 4) == price;

    private static string Reason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > 1000) throw new ArgumentException("Reason must fit 1000 characters.");
        return reason;
    }
}
