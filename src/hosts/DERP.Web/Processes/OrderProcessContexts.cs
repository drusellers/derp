using DERP.Abstractions;
using DERP.Customers;
using DERP.OrderToCash;
using DERP.PaymentTerms;
using DERP.Processes;
using DERP.ProcureToPay;
using DERP.Purchasing;
using DERP.Sales;
using DERP.Vendors;
using DERP.Web.Operations;
using DERP.Web.Pages;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Processes;

public sealed record SalesProcessContext(SalesOrder Order, OrderFlow Flow, OrderFulfillment Fulfillment, OrderLearningFacts Facts)
{
    public WorkflowHint Hint => OrderProcessHints.Sales(Order, Flow, Fulfillment, Facts.Credit, Order.ShipToId is not null,
        OrderWizardFacts.FinanceSuggestion(Facts));
}
public sealed record PurchasingProcessContext(PurchaseOrder Order, PurchaseFlow Flow, IReadOnlyList<PurchaseLineSchedule> Schedules, OrderLearningFacts Facts)
{
    public WorkflowHint Hint => OrderProcessHints.Purchasing(Order, Flow, Schedules, Facts.Credit, null, OrderWizardFacts.FinanceSuggestion(Facts));
}

public sealed class SalesGuidedProcess(SalesDbContext orders, CustomersDbContext customers, WebBusinessOperations operations,
    IOperationAuthorizer authorizer, ProcessPresentation presentation) : IGuidedProcess<SalesProcessContext>
{
    public ProcessDefinition Definition => ProcessMap.OrderToCash;
    public async Task<SalesProcessContext> ResolveContext(ProcessSubject subject, CancellationToken ct)
    {
        if (!presentation.Visible) throw new InvalidOperationException("Guided processes are disabled.");
        if (subject.Type != "sales.order" || subject.Id == Guid.Empty) throw new ArgumentException("Select a sales order.");
        using var resolution = UiDiagnostics.Start("context.resolve", "processes.order-to-cash");
        await OrderWizardFacts.Require(authorizer, "ReadOrder", subject.Id, ct);
        var order = await orders.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == subject.Id, ct)
            ?? throw new KeyNotFoundException("Sales order not found.");
        await OrderWizardFacts.Require(authorizer, "ReadCustomer", order.CustomerId, ct);
        var partner = await customers.Customers.AsNoTracking().Where(c => c.Id == order.CustomerId).Select(c => c.Name).SingleAsync(ct);
        var workflow = await operations.Sales(false, ct);
        // Each authorized projection is resolved once, sequentially. No step issues its own query.
        var flow = await workflow.OrderLineage(order.Id, ct);
        var fulfillment = await workflow.Fulfillment(order.Id, ct);
        var credit = await workflow.CheckOrderCredit(order.Id, ct);
        var finance = await workflow.OrderFinance(order.Id, ct);
        var previews = await workflow.OrderActions(order.Id, ct);
        var permissions = await OrderWizardFacts.Permissions(authorizer, order.Id, order.CustomerId, false,
            flow.Invoices.Where(i => i.Status == DERP.Receivables.DocumentStatus.Posted).Select(i => i.Id), ct);
        var documents = new List<ProcessDocumentLink>();
        foreach (var invoice in flow.Invoices)
        {
            documents.Add(new($"Invoice {invoice.Number} · {invoice.Status} · applied {invoice.Applied:0.00} / {invoice.Total:0.00}", "/OrderToCash/Invoices/Details", invoice.Id, "invoice"));
            if (invoice.JournalId is { } journal) await OrderWizardFacts.Journal(documents, authorizer, journal, $"Invoice {invoice.Number} journal", ct);
            foreach (var application in invoice.Applications)
                documents.Add(new($"Application of {application.Amount:0.00} from receipt {application.ReceiptNumber}", "/OrderToCash/Invoices/Details", invoice.Id, "application"));
        }
        await OrderWizardFacts.CashDocuments(documents, authorizer, finance, order.Id, false, ct);
        foreach (var shipment in fulfillment.Shipments)
            documents.Add(new($"Posted shipment · {shipment.ShipmentDate:yyyy-MM-dd} · {shipment.Lines.Count} lines", "/Warehouse/Fulfill", order.Id, "goods"));
        var facts = new OrderLearningFacts(order.Id, order.Number, partner, order.Status.ToString(), false,
            order.Lines.Count > 0 && order.ShipToId is not null && (!order.TaxRequired || order.CurrentTaxCalculationId is not null),
            order.Lines.Count, fulfillment.Lines.Count(l => l.Schedule is not null), fulfillment.Lines.Count(l => l.Remaining == 0), fulfillment.Lines.Any(l => l.Shipped > 0), fulfillment.Lines.Count(l => l.Remaining > 0 && l.Allocated >= l.Remaining), fulfillment.Lines.Any(l => l.Allocated > 0),
            flow.Lines.Count(l => l.Posted == l.Ordered), flow.Lines.Any(l => l.Posted > 0), flow.Invoices.Count(i => i.Status == DERP.Receivables.DocumentStatus.Draft),
            flow.Invoices.Count(i => i.Status == DERP.Receivables.DocumentStatus.Posted), flow.Invoices.Sum(i => i.Remaining ?? 0),
            order.Status == OrderStatus.Accepted && flow.Lines.Any(l => l.Available > 0), order.Total, credit, finance, previews, permissions, documents.AsReadOnly());
        return new(order, flow, fulfillment, facts);
    }
    public Task<IReadOnlyList<StepEvaluation>> Evaluate(SalesProcessContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(OrderProcessEvaluation.Evaluate(context.Facts));
    }
}

public sealed class PurchasingGuidedProcess(PurchasingDbContext orders, VendorsDbContext vendors, WebBusinessOperations operations,
    IOperationAuthorizer authorizer, ProcessPresentation presentation) : IGuidedProcess<PurchasingProcessContext>
{
    public ProcessDefinition Definition => ProcessMap.ProcureToPay;
    public async Task<PurchasingProcessContext> ResolveContext(ProcessSubject subject, CancellationToken ct)
    {
        if (!presentation.Visible) throw new InvalidOperationException("Guided processes are disabled.");
        if (subject.Type != "purchase.order" || subject.Id == Guid.Empty) throw new ArgumentException("Select a purchase order.");
        using var resolution = UiDiagnostics.Start("context.resolve", "processes.procure-to-pay");
        await OrderWizardFacts.Require(authorizer, "ReadPurchaseOrder", subject.Id, ct);
        var order = await orders.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == subject.Id, ct)
            ?? throw new KeyNotFoundException("Purchase order not found.");
        await OrderWizardFacts.Require(authorizer, "ReadVendor", order.VendorId, ct);
        var partner = await vendors.Vendors.AsNoTracking().Where(v => v.Id == order.VendorId).Select(v => v.Name).SingleAsync(ct);
        var workflow = await operations.Purchasing(false, ct);
        var flow = await workflow.OrderLineage(order.Id, ct);
        var credit = await workflow.CheckOrderCredit(order.Id, ct);
        var finance = await workflow.OrderFinance(order.Id, ct);
        var previews = await workflow.OrderActions(order.Id, ct);
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        var schedules = await orders.LineSchedules.AsNoTracking().Where(s => lineIds.Contains(s.PurchaseOrderLineId)).ToArrayAsync(ct);
        var permissions = await OrderWizardFacts.Permissions(authorizer, order.Id, order.VendorId, true,
            flow.Invoices.Where(i => i.Invoice.Status == DERP.Payables.DocumentStatus.Posted).Select(i => i.Invoice.Id), ct);
        var documents = new List<ProcessDocumentLink>();
        foreach (var receipt in flow.Receipts)
        {
            documents.Add(new($"Goods receipt {receipt.Number} · {receipt.AccountingDate:yyyy-MM-dd} · {receipt.Total:0.00}", "/ProcureToPay/Orders/Details", order.Id, "goods"));
            await OrderWizardFacts.Journal(documents, authorizer, receipt.JournalEntryId, $"Receipt {receipt.Number} accrual journal", ct);
        }
        foreach (var link in flow.Invoices)
        {
            var invoice = link.Invoice;
            documents.Add(new($"Vendor invoice {invoice.Number} · {invoice.Status} · applied {link.Applied:0.00} / {invoice.Total:0.00}", "/ProcureToPay/Invoices/Details", invoice.Id, "invoice"));
            if (invoice.JournalEntryId is { } journal) await OrderWizardFacts.Journal(documents, authorizer, journal, $"Vendor invoice {invoice.Number} journal", ct);
            foreach (var application in link.Applications)
                documents.Add(new($"Application of {application.Amount:0.00} from payment {application.PaymentNumber}", "/ProcureToPay/Invoices/Details", invoice.Id, "application"));
        }
        await OrderWizardFacts.CashDocuments(documents, authorizer, finance, order.Id, true, ct);
        var facts = new OrderLearningFacts(order.Id, order.Number, partner, order.Status.ToString(), true, order.Lines.Count > 0,
            order.Lines.Count, schedules.Length, flow.Lines.Count(l => l.Received == l.Ordered), flow.Lines.Any(l => l.Received > 0), 0, false,
            flow.Lines.Count(l => l.Invoiced == l.Ordered), flow.Lines.Any(l => l.Invoiced > 0), flow.Invoices.Count(i => i.Invoice.Status == DERP.Payables.DocumentStatus.Draft),
            flow.Invoices.Count(i => i.Invoice.Status == DERP.Payables.DocumentStatus.Posted), flow.Invoices.Sum(i => i.Remaining ?? 0),
            order.Status == PurchaseOrderStatus.Accepted && flow.Lines.Any(l => l.Received > l.ReservedForInvoice + l.Invoiced),
            credit.OrderTotal, credit, finance, previews, permissions, documents.AsReadOnly());
        return new(order, flow, schedules, facts);
    }
    public Task<IReadOnlyList<StepEvaluation>> Evaluate(PurchasingProcessContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(OrderProcessEvaluation.Evaluate(context.Facts));
    }
}

internal static class OrderWizardFacts
{
    internal static async Task Require(IOperationAuthorizer authorizer, string verb, Guid resource, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(verb, resource, ct)) throw new UnauthorizedAccessException();
    }
    internal static async Task<IReadOnlySet<string>> Permissions(IOperationAuthorizer authorizer, Guid order, Guid partner, bool purchasing,
        IEnumerable<Guid> invoices, CancellationToken ct)
    {
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, verb, resource) in new[]
        {
            ("edit", purchasing ? "AddPurchaseOrderLine" : "AddOrderLine", order),
            ("schedule", purchasing ? "SchedulePurchaseOrderLine" : "ScheduleOrderLine", order),
            ("goods", purchasing ? "ReceivePurchaseOrder" : "ShipOrder", order),
            ("prepare", purchasing ? "PrepareVendorInvoice" : "PrepareInvoice", order),
            ("cash", purchasing ? "RecordVendorPayment" : "RecordReceipt", partner),
            ("assign", "AssignOrderPayment", order), ("allocate", "AllocateStock", order)
        }) if (await authorizer.IsAllowed(verb, resource, ct)) allowed.Add(key);
        foreach (var invoice in invoices)
            if (await authorizer.IsAllowed(purchasing ? "ApplyVendorPayment" : "ApplyReceipt", invoice, ct)) allowed.Add("apply");
        return allowed;
    }
    internal static async Task Journal(List<ProcessDocumentLink> documents, IOperationAuthorizer authorizer, Guid id, string label, CancellationToken ct)
    {
        if (documents.Any(d => d.Kind == "journal" && d.Id == id)) return;
        if (await authorizer.IsAllowed("ReadJournal", id, ct)) documents.Add(new(label, "/Finance/Journals/Details", id, "journal"));
    }
    internal static async Task CashDocuments(List<ProcessDocumentLink> documents, IOperationAuthorizer authorizer, OrderFinanceSnapshot finance, Guid order, bool purchasing, CancellationToken ct)
    {
        foreach (var cash in finance.Cash.Where(c => c.SourceOrderId == order || c.AssignedOrderId == order || c.AppliedHere))
        {
            documents.Add(new($"{(purchasing ? "Payment" : "Receipt")} {cash.Number} · {cash.Status} · {cash.Amount:0.00}", purchasing ? "/ProcureToPay/Payments/Details" : "/OrderToCash/Receipts/Details", cash.Id, "cash"));
            if (cash.JournalEntryId is { } journal) await Journal(documents, authorizer, journal, $"Cash document {cash.Number} journal", ct);
        }
    }
    internal static string? FinanceSuggestion(OrderLearningFacts facts) => new OrderWorkspace(facts.OrderId, facts.Number, facts.Partner, facts.Purchasing,
        facts.Lifecycle is "Draft" or "Accepted" or "PendingApproval", facts.Credit, facts.Finance, "Submit", new()).SuggestedAction;
}
