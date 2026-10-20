using DERP.Abstractions;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting;

public sealed record DocumentPreview(Guid ResourceId, Guid Version, DateTimeOffset EvaluatedAt,
    string Operation, DecisionEvaluation Evaluation);

public sealed partial class SalesAccounting
{
    private sealed record SelectedOrderLine(SalesOrderLine Line, decimal Quantity);
    private sealed record Preparation(DecisionEvaluation Evaluation, IReadOnlyList<SelectedOrderLine> Lines);

    private static async Task<Preparation> EvaluatePreparation(AccountingSession session, SalesOrder order,
        IReadOnlyDictionary<Guid, decimal>? quantities, bool permitted, CancellationToken ct)
    {
        var graph = OperationGraph("PrepareInvoice");
        if (!permitted) return new(graph.Evaluate(_ => false), []);
        if (order.Status != OrderStatus.Accepted) return new(graph.Evaluate(id => id == "permitted"), []);
        var rm = session.Receivables;
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        var billed = await rm.InvoiceLines.Where(l => lineIds.Contains(l.SalesOrderLineId)
                && rm.Invoices.Any(i => i.Id == l.InvoiceId && i.Status != DocumentStatus.Cancelled))
            .GroupBy(l => l.SalesOrderLineId).Select(g => new { Id = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(g => g.Id, g => g.Quantity, ct);
        var selection = quantities is null || quantities.Count > 0 && !quantities.Keys.Except(lineIds).Any();
        var selected = order.Lines.Where(l => quantities is null || quantities.ContainsKey(l.Id))
            .Select(l => new SelectedOrderLine(l, quantities is null ? l.Quantity - billed.GetValueOrDefault(l.Id) : quantities.GetValueOrDefault(l.Id)))
            .Where(l => quantities is not null || l.Quantity != 0).ToArray();
        var evaluation = graph.Evaluate(id => id switch
        {
            "permitted" => permitted,
            "state" => order.Status == OrderStatus.Accepted,
            "selection" => selection,
            "quantity" => selected.Length > 0 && selected.All(l => l.Quantity > 0 && l.Quantity <= l.Line.Quantity - billed.GetValueOrDefault(l.Line.Id)),
            _ => throw new InvalidOperationException("Unknown preparation decision.")
        });
        return new(evaluation, selected);
    }

    private async Task<DecisionEvaluation> EvaluateInvoice(AccountingSession session, Invoice invoice,
        string operation, bool permitted, CancellationToken ct)
    {
        if (operation is not ("PostInvoice" or "CancelDraftInvoice")) throw new ArgumentException("Unknown invoice operation.", nameof(operation));
        var accountsValid = operation == "PostInvoice" && permitted && invoice.Status == DocumentStatus.Draft
            && await AccountsValid(session, ct);
        return OperationGraph(operation).Evaluate(id => id switch
        {
            "permitted" => permitted,
            "state" => invoice.Status == DocumentStatus.Draft,
            "total" => invoice.Lines.Count > 0 && invoice.Total > 0 && invoice.Lines.Sum(l => l.Amount) == invoice.Total,
            "accounts" => accountsValid,
            _ => throw new InvalidOperationException("Unknown invoice decision.")
        });
    }

    public Task<DocumentPreview> ExplainInvoice(Guid invoiceId, string operation, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("ReadInvoice", invoiceId, ct);
        var permitted = await authorizer.IsAllowed(operation, invoiceId, ct);
        var invoice = await session.Receivables.Invoices.Include(i => i.Lines).SingleAsync(i => i.Id == invoiceId, ct);
        return new DocumentPreview(invoiceId, invoice.Version, timeProvider.GetUtcNow(), operation,
            await EvaluateInvoice(session, invoice, operation, permitted, ct));
    }, ct);

    public Task<OrderPreview> ExplainPreparation(Guid orderId, IReadOnlyDictionary<Guid, decimal>? quantities = null,
        CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var permitted = await authorizer.IsAllowed("PrepareInvoice", orderId, ct);
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        return new OrderPreview(orderId, order.Version, timeProvider.GetUtcNow(), "PrepareInvoice",
            (await EvaluatePreparation(session, order, quantities, permitted, ct)).Evaluation);
    }, ct);

    public Task<IReadOnlyList<OrderPreview>> OrderActions(Guid orderId, CancellationToken ct = default) => Run<IReadOnlyList<OrderPreview>>(async session =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var results = new List<OrderPreview>();
        foreach (var operation in new[] { "SubmitOrder", "ReviseOrder", "CancelOrder", "CloseOrder", "PrepareInvoice" })
        {
            var permitted = await authorizer.IsAllowed(operation, orderId, ct);
            results.Add(new(orderId, order.Version, timeProvider.GetUtcNow(), operation,
                await EvaluateOrder(session, order, operation, permitted, ct)));
        }
        return results.AsReadOnly();
    }, ct);
}
