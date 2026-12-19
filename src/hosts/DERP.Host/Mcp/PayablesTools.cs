using DERP.Web.Operations;
using System.ComponentModel;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Payables;
using DERP.ProcureToPay;
using DERP.Web.Api;
using DERP.Web.Processes;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Npgsql;

namespace DERP.Web.Mcp;

/// <summary>Explicit local tools, never arbitrary CRUD or automatic posting.</summary>
[McpServerToolType, McpToolOwner("DERP.Payables")]
public sealed class PayablesTools(WebBusinessOperations processes)
{
    [McpServerTool(Name = "vendor_bill_options", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Find active vendors and Expense accounts before entering a bill. Bounded search, no writes.")]
    public Task<ExpenseBillOptions> Options(string? vendorSearch = null, string? accountSearch = null, int limit = 50, CancellationToken ct = default) =>
        Run(async () => await (await processes.Payables(false, ct)).ExpenseBillSetup(vendorSearch, accountSearch, limit, ct));

    [McpServerTool(Name = "create_vendor_bill_draft", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("Create a standalone expense bill DRAFT only. Supply a stable UUID and vendor's invoice number, dates and positive expense lines. Never posts or pays. Review separately before posting. Reuse the same ID only for an identical retry.")]
    public Task<Invoice> Create(CreateExpenseBillRequest request, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).PrepareExpenseBill(request.Id, request.VendorId, request.VendorInvoiceNumber,
            request.InvoiceDate, request.Lines, request.DueDate, request.PaymentTermCode, ct));

    [McpServerTool(Name = "list_vendor_invoices", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("List vendor invoices, including expense bills and receipt-matched invoices. Status values: 0 draft, 1 posted, 2 cancelled.")]
    public Task<IReadOnlyList<VendorInvoiceSummary>> List(Guid? vendorId = null, DocumentStatus? status = null, int limit = 50, int offset = 0, CancellationToken ct = default) =>
        Run(async () => await (await processes.Payables(false, ct)).ListVendorInvoices(vendorId, status, limit, offset, ct));

    [McpServerTool(Name = "get_vendor_invoice", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Read an invoice's captured lines, status and current version. Use the version for explicit post/cancel/application requests.")]
    public Task<Invoice> Get(Guid invoiceId, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).GetVendorInvoice(invoiceId, ct));

    [McpServerTool(Name = "vendor_invoice_history", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Read retained command evidence and decision traces. This is history, not a new evaluation.")]
    public Task<IReadOnlyList<PayablesOperation>> History(Guid invoiceId, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).PayablesHistory(invoiceId, ct));

    [McpServerTool(Name = "preview_vendor_invoice_posting", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Predict posting checks for a date without posting, reserving funds, approving or paying. Commands check the rules again.")]
    public Task<OperationPreview> Preview(Guid invoiceId, DateOnly accountingDate, CancellationToken ct = default) => Run(async () =>
    {
        var invoice = await (await processes.Payables(false, ct)).GetVendorInvoice(invoiceId, ct);
        var workflow = invoice.Kind == InvoiceKind.ExpenseBill ? await processes.Payables(true, ct) : await processes.Purchasing(true, ct);
        return await workflow.ExplainInvoice(invoiceId, "PostVendorInvoice", accountingDate, ct);
    });

    [McpServerTool(Name = "post_vendor_invoice", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("EXPLICIT accounting action after review: post a draft invoice and balanced GL journal atomically. Posted documents cannot be edited/cancelled. Does not pay the vendor. Requires a stable command UUID and the version read from get_vendor_invoice.")]
    public Task<Guid> Post(Guid invoiceId, PostPayableRequest request, CancellationToken ct = default) => Run(async () =>
    {
        PayablesApiEndpoints.Require(request.CommandId); PayablesApiEndpoints.Require(request.ExpectedVersion);
        var invoice = await (await processes.Payables(false, ct)).GetVendorInvoice(invoiceId, ct);
        var workflow = invoice.Kind == InvoiceKind.ExpenseBill ? await processes.Payables(true, ct) : await processes.Purchasing(true, ct);
        return await workflow.PostVendorInvoice(request.CommandId, invoiceId, request.AccountingDate, ct, request.ExpectedVersion);
    });

    [McpServerTool(Name = "cancel_vendor_invoice_draft", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("Explicitly cancel an unposted draft with a reason and expected version. Retains history. Cannot reverse a posted bill.")]
    public Task<string> Cancel(Guid invoiceId, CancelVendorInvoiceRequest request, CancellationToken ct = default) => Run(async () =>
    {
        PayablesApiEndpoints.Require(request.CommandId); PayablesApiEndpoints.Require(request.ExpectedVersion);
        await (await processes.Payables(false, ct)).CancelDraftVendorInvoice(request.CommandId, invoiceId, request.Reason, ct, request.ExpectedVersion);
        return "Draft cancelled; no GL reversal or money movement.";
    });

    [McpServerTool(Name = "record_vendor_payment_draft", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("Record a DRAFT of money actually paid outside DERP. Does not contact a bank or post. Posting and application are separate explicit actions.")]
    public Task<Payment> RecordPayment(RecordVendorPaymentRequest request, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).RecordVendorPayment(request.Id, request.VendorId, request.PaymentDate, request.Amount, request.Reference, ct));

    [McpServerTool(Name = "get_vendor_payment", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Read a payment's state and version before posting or applying it.")]
    public Task<Payment> GetPayment(Guid paymentId, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).GetVendorPayment(paymentId, ct));

    [McpServerTool(Name = "post_vendor_payment", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("Explicitly post an already-recorded payment: debit AP, credit Cash. Does not transmit money or settle a particular invoice until applied.")]
    public Task<Guid> PostPayment(Guid paymentId, PostPayableRequest request, CancellationToken ct = default) => Run(async () =>
    {
        PayablesApiEndpoints.Require(request.CommandId); PayablesApiEndpoints.Require(request.ExpectedVersion);
        return await (await processes.Payables(true, ct, cash: true)).PostVendorPayment(request.CommandId, paymentId, request.AccountingDate, ct, request.ExpectedVersion);
    });

    [McpServerTool(Name = "apply_vendor_payment", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true), Description("Explicitly allocate posted payment to a posted bill of the same vendor using current document versions. No new GL entry. Cannot use a payment assigned to another order for a standalone bill.")]
    public Task<PaymentApplication> Apply(Guid invoiceId, ApplyVendorPaymentRequest request, CancellationToken ct = default) => Run(async () =>
    {
        PayablesApiEndpoints.Require(request.Id); PayablesApiEndpoints.Require(request.InvoiceVersion); PayablesApiEndpoints.Require(request.PaymentVersion);
        return await (await processes.Payables(false, ct)).ApplyVendorPayment(request.Id, invoiceId, request.PaymentId,
            request.Amount, request.ApplicationDate, ct, request.InvoiceVersion, request.PaymentVersion);
    });

    [McpServerTool(Name = "vendor_statement", ReadOnly = true, OpenWorld = false, UseStructuredContent = true), Description("Read open posted invoices and unapplied posted payments as of an inclusive date.")]
    public Task<VendorStatement> Statement(Guid vendorId, DateOnly asOf, CancellationToken ct = default) => Run(async () =>
        await (await processes.Payables(false, ct)).Statement(vendorId, asOf, ct));

    private static async Task<T> Run<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (OperationBlockedException ex) { throw new McpException(JsonSerializer.Serialize(new { title = "Operation blocked", evaluation = ex.Evaluation })); }
        catch (UnauthorizedAccessException) { throw new McpException("Operation access denied."); }
        catch (KeyNotFoundException) { throw new McpException("Resource was not found."); }
        catch (DbUpdateConcurrencyException) { throw new McpException("Resource changed; read it again before retrying with a new command ID."); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" or "23503" or "23514" })
        { throw new McpException("A uniqueness, reference or accounting constraint rejected the request."); }
        catch (ArgumentException ex) { throw new McpException(ex.Message); }
        catch (InvalidOperationException ex) { throw new McpException(ex.Message); }
    }
}
