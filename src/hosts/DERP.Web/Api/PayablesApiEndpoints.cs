using DERP.Web.Operations;
using System.Text.Json.Serialization;
using DERP.Payables;
using DERP.ProcureToPay;
using DERP.Web.Processes;

namespace DERP.Web.Api;

public sealed record CreateExpenseBillRequest(
    [property: JsonRequired] Guid Id, [property: JsonRequired] Guid VendorId,
    [property: JsonRequired] string VendorInvoiceNumber, [property: JsonRequired] DateOnly InvoiceDate,
    [property: JsonRequired] ExpenseBillLine[] Lines, DateOnly? DueDate = null, string? PaymentTermCode = null);
public sealed record PostPayableRequest([property: JsonRequired] Guid CommandId,
    [property: JsonRequired] Guid ExpectedVersion, [property: JsonRequired] DateOnly AccountingDate);
public sealed record CancelVendorInvoiceRequest([property: JsonRequired] Guid CommandId,
    [property: JsonRequired] Guid ExpectedVersion, [property: JsonRequired] string Reason);
public sealed record RecordVendorPaymentRequest([property: JsonRequired] Guid Id, [property: JsonRequired] Guid VendorId,
    [property: JsonRequired] DateOnly PaymentDate, [property: JsonRequired] decimal Amount, [property: JsonRequired] string Reference);
public sealed record ApplyVendorPaymentRequest([property: JsonRequired] Guid Id, [property: JsonRequired] Guid PaymentId,
    [property: JsonRequired] Guid InvoiceVersion, [property: JsonRequired] Guid PaymentVersion,
    [property: JsonRequired] decimal Amount, [property: JsonRequired] DateOnly ApplicationDate);

public static class PayablesApiEndpoints
{
    public static IEndpointRouteBuilder MapPayablesApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/fms/payables").WithTags("Accounts payable");
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/bill-options", async (string? vendorSearch, string? accountSearch, int? limit, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).ExpenseBillSetup(vendorSearch, accountSearch, limit ?? 50, ct)))).WithProjection("payables.bill-options", "choices");
        api.MapGet("/invoices", async (Guid? vendorId, DocumentStatus? status, int? limit, int? offset, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).ListVendorInvoices(vendorId, status, limit ?? 50, offset ?? 0, ct)))).WithResource("payables.invoices", "list", "read");
        api.MapGet("/invoices/{id:guid}", async (Guid id, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).GetVendorInvoice(id, ct)))).WithResource("payables.invoices", "show", "read");
        api.MapGet("/invoices/{id:guid}/history", async (Guid id, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).PayablesHistory(id, ct)))).WithResource("payables.invoices", "history", "read");
        api.MapPost("/invoices", async (CreateExpenseBillRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).PrepareExpenseBill(
                r.Id, r.VendorId, r.VendorInvoiceNumber, r.InvoiceDate, r.Lines, r.DueDate, r.PaymentTermCode, ct)))).WithResource("payables.invoices", "create-expense-bill", "write", ["vendors.vendors", "gl.accounts", "payment-terms.definitions"]);
        api.MapGet("/invoices/{id:guid}/posting-preview", async (Guid id, DateOnly accountingDate, WebBusinessOperations p, CancellationToken ct) =>
        {
            var invoice = await (await p.Payables(false, ct)).GetVendorInvoice(id, ct);
            var workflow = invoice.Kind == InvoiceKind.ExpenseBill ? await p.Payables(true, ct) : await p.Purchasing(true, ct);
            return Results.Ok(ApiDocument<object>.Create(await workflow.ExplainInvoice(id, "PostVendorInvoice", accountingDate, ct)));
        }).WithProjection("payables.posting-preview", "preview");
        api.MapPost("/invoices/{id:guid}/post", async (Guid id, PostPayableRequest r, WebBusinessOperations p, CancellationToken ct) =>
        {
            Require(r.CommandId); Require(r.ExpectedVersion);
            var invoice = await (await p.Payables(false, ct)).GetVendorInvoice(id, ct);
            var workflow = invoice.Kind == InvoiceKind.ExpenseBill ? await p.Payables(true, ct) : await p.Purchasing(true, ct);
            return Results.Ok(ApiDocument<object>.Create(new { invoiceId = id,
                journalEntryId = await workflow.PostVendorInvoice(r.CommandId, id, r.AccountingDate, ct, r.ExpectedVersion) }));
        }).WithResource("payables.invoices", "post", "write", ["gl.journals", "gl.postings", "gl.periods"]);
        api.MapPost("/invoices/{id:guid}/cancel", async (Guid id, CancelVendorInvoiceRequest r, WebBusinessOperations p, CancellationToken ct) =>
        {
            Require(r.CommandId); Require(r.ExpectedVersion);
            await (await p.Payables(false, ct)).CancelDraftVendorInvoice(r.CommandId, id, r.Reason, ct, r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(new { invoiceId = id, status = "Cancelled" }));
        }).WithResource("payables.invoices", "cancel", "write");
        api.MapPost("/payments", async (RecordVendorPaymentRequest r, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).RecordVendorPayment(
                r.Id, r.VendorId, r.PaymentDate, r.Amount, r.Reference, ct)))).WithResource("payables.payments", "record", "write", ["vendors.vendors"]);
        api.MapGet("/payments/{id:guid}", async (Guid id, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).GetVendorPayment(id, ct)))).WithResource("payables.payments", "show", "read");
        api.MapPost("/payments/{id:guid}/post", async (Guid id, PostPayableRequest r, WebBusinessOperations p, CancellationToken ct) =>
        {
            Require(r.CommandId); Require(r.ExpectedVersion);
            return Results.Ok(ApiDocument<object>.Create(new { paymentId = id,
                journalEntryId = await (await p.Payables(true, ct, cash: true)).PostVendorPayment(r.CommandId, id, r.AccountingDate, ct, r.ExpectedVersion) }));
        }).WithResource("payables.payments", "post", "write", ["gl.journals", "gl.postings", "gl.periods"]);
        api.MapPost("/invoices/{id:guid}/applications", async (Guid id, ApplyVendorPaymentRequest r, WebBusinessOperations p, CancellationToken ct) =>
        {
            Require(r.Id); Require(r.InvoiceVersion); Require(r.PaymentVersion);
            return Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).ApplyVendorPayment(
                r.Id, id, r.PaymentId, r.Amount, r.ApplicationDate, ct, r.InvoiceVersion, r.PaymentVersion)));
        }).WithResource("payables.invoices", "apply-payment", "write", ["payables.payments"]);
        api.MapGet("/vendors/{id:guid}/statement", async (Guid id, DateOnly asOf, WebBusinessOperations p, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await (await p.Payables(false, ct)).Statement(id, asOf, ct)))).WithProjection("payables.statement", "statement");
        return endpoints;
    }
    internal static void Require(Guid id) { if (id == Guid.Empty) throw new ArgumentException("Nonempty command/document versions are required."); }
}
