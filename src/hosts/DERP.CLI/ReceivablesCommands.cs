using System.CommandLine;
using DERP.Receivables;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Receivables()
    {
        var group = new Command("ar", "Customer invoicing, cash receipts, applications and receivables inquiry.");
        var options = new SalesCliOptions();
        options.AddTo(group);
        group.Subcommands.Add(CustomerInvoices(options));
        group.Subcommands.Add(CashReceipts(options));
        var customers = new Command("customer", "Customer subledger inquiry.");
        var number = new Argument<string>("number");
        var asOf = Required("--as-of", "Inclusive accounting/application date, yyyy-MM-dd.");
        var statement = new Command("statement", "Open invoices and unapplied receipts for a customer.") { number, asOf };
        BindSales(statement, options, false, async (s, p, ct) => new(await s.Workflow.Statement(
            await s.Customer(p.GetValue(number)!, ct), Date(p.GetValue(asOf)!), ct)));
        customers.Subcommands.Add(statement);
        group.Subcommands.Add(customers);
        var reconcileDate = Required("--as-of", "Inclusive accounting date, yyyy-MM-dd.");
        var reconcile = new Command("reconcile", "Compare posted invoices minus receipts with GL AR.") { reconcileDate };
        BindSales(reconcile, options, false, async (s, p, ct) => new(await s.Workflow.Reconcile(Date(p.GetValue(reconcileDate)!), ct)), accounts: true);
        group.Subcommands.Add(reconcile);
        return group;
    }

    private Command CustomerInvoices(SalesCliOptions options)
    {
        var group = new Command("invoice", "Prepare from accepted orders, then explicitly post or cancel drafts.");
        AddReceivablesInquiry(group, options, invoice: true);
        foreach (var preview in new[] { false, true })
        {
            var id = CallerId();
            var order = CallerId("--order");
            var date = Required("--date", "Invoice date, yyyy-MM-dd.");
            var due = new Option<string?>("--due") { Description = "Optional due-date override, yyyy-MM-dd; omitted uses payment terms." };
            var term = new Option<string?>("--term") { Description = "Optional invoice payment-term override." };
            var file = new Option<string?>("--file") { Description = "JSON order-line/quantity array, '-' for stdin; omitted selects remaining unreserved order quantities." };
            var command = new Command(preview ? "preview-prepare" : "prepare", preview
                ? "Preview quantity/state eligibility only; does not validate invoice/due dates or reserve quantities."
                : "Prepare a draft invoice; drafts reserve quantities, independent of shipping.") { order, file };
            if (!preview) { command.Options.Add(id); command.Options.Add(date); command.Options.Add(due); command.Options.Add(term); }
            BindSales(command, options, !preview, async (s, p, ct) =>
            {
                var so = await s.Order(p.GetValue(order), ct);
                var selected = await BillingLines(p.GetValue(file), ct);
                return preview ? PreviewResult(await s.Workflow.ExplainPreparation(so.Id, selected, ct))
                    : new(await s.Workflow.PrepareInvoice(Nonempty(p.GetValue(id)), so.Id, Date(p.GetValue(date)!), p.GetValue(due) is { } dueDate ? Date(dueDate) : null, selected, ct, p.GetValue(term)));
            });
            group.Subcommands.Add(command);
        }
        var validateId = new Argument<Guid>("invoice-id");
        var validate = new Command("validate", "Read-only posting eligibility (state, total, accounts); no accounting-date policy evaluation.") { validateId };
        BindSales(validate, options, false, async (s, p, ct) => PreviewResult(await s.Workflow.ExplainInvoice(
            (await s.Invoice(p.GetValue(validateId), ct)).Id, "PostInvoice", ct)), accounts: true);
        group.Subcommands.Add(validate);
        AddReceivablesPosting(group, options, invoice: true);
        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("invoice-id");
            var commandId = CallerId("--command-id");
            var reason = Required("--reason", "Cancellation reason, up to 1000 characters.");
            var command = new Command(preview ? "preview-cancel" : "cancel", "Cancel only a draft invoice, retaining history and releasing reserved quantities.") { id };
            if (!preview) { command.Options.Add(commandId); command.Options.Add(reason); }
            BindSales(command, options, !preview, async (s, p, ct) =>
            {
                var bill = await s.Invoice(p.GetValue(id), ct);
                return preview ? PreviewResult(await s.Workflow.ExplainInvoice(bill.Id, "CancelDraftInvoice", ct))
                    : new(await s.Workflow.CancelDraftInvoice(Nonempty(p.GetValue(commandId)), bill.Id, p.GetValue(reason)!, ct));
            });
            group.Subcommands.Add(command);
        }
        return group;
    }

    private Command CashReceipts(SalesCliOptions options)
    {
        var group = new Command("receipt", "Customer cash receipts, not physical goods receipts; no bank transmission.");
        AddReceivablesInquiry(group, options, invoice: false);
        var id = CallerId();
        var customer = Required("--customer", "Customer public number.");
        var date = Required("--date", "Receipt date, yyyy-MM-dd.");
        var amount = Required("--amount", "Positive amount, up to two decimal places.");
        var reference = Required("--reference", "Receipt reference, up to 200 characters.");
        var create = new Command("create", "Record a draft cash receipt; posting is separate.") { id, customer, date, amount, reference };
        BindSales(create, options, true, async (s, p, ct) => new(await s.Workflow.RecordReceipt(
            Nonempty(p.GetValue(id)), await s.Customer(p.GetValue(customer)!, ct), Date(p.GetValue(date)!), Amount(p.GetValue(amount)), p.GetValue(reference)!, ct)));
        group.Subcommands.Add(create);
        AddReceivablesPosting(group, options, invoice: false);
        var receipt = new Argument<Guid>("receipt-id");
        var invoice = CallerId("--invoice");
        var application = CallerId();
        var applicationDate = Required("--date", "Application date, yyyy-MM-dd; on/after both accounting dates.");
        var applicationAmount = Required("--amount", "Amount to allocate, up to two decimal places.");
        var apply = new Command("apply", "Allocate posted cash to a posted invoice of the same customer; no GL effect.")
            { receipt, invoice, application, applicationDate, applicationAmount };
        BindSales(apply, options, true, async (s, p, ct) => new(await s.Workflow.ApplyReceipt(
            Nonempty(p.GetValue(application)), (await s.Invoice(p.GetValue(invoice), ct)).Id, (await s.Receipt(p.GetValue(receipt), ct)).Id,
            Amount(p.GetValue(applicationAmount)), Date(p.GetValue(applicationDate)!), ct)));
        group.Subcommands.Add(apply);
        return group;
    }

    private void AddReceivablesPosting(Command group, SalesCliOptions options, bool invoice)
    {
        var id = new Argument<Guid>(invoice ? "invoice-id" : "receipt-id");
        var date = Required("--date", "Accounting date, yyyy-MM-dd. Replaying the document with this same date returns its journal.");
        var command = new Command("post", "Atomically post document and GL; replay uses document UUID/date, not a separate command ID.") { id, date };
        BindSales(command, options, true, async (s, p, ct) =>
        {
            var documentId = invoice ? (await s.Invoice(p.GetValue(id), ct)).Id : (await s.Receipt(p.GetValue(id), ct)).Id;
            var day = Date(p.GetValue(date)!);
            var journalId = invoice ? await s.Workflow.PostInvoice(documentId, day, ct) : await s.Workflow.PostReceipt(documentId, day, ct);
            return new(new { documentId, journalEntryId = journalId, accountingDate = day, status = "Posted" });
        }, accounts: true);
        group.Subcommands.Add(command);
    }

    private void AddReceivablesInquiry(Command group, SalesCliOptions options, bool invoice)
    {
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var status = new Option<DocumentStatus?>("--status");
        var customer = new Option<string?>("--customer");
        var list = new Command("list", "List by date/UUID, with optional customer/status filters.") { limit, offset, status, customer };
        BindSales(list, options, false, async (s, p, ct) =>
        {
            var size = Page(p, limit, offset);
            Guid? customerId = p.GetValue(customer) is { } number ? await s.Customer(number, ct) : null;
            var state = p.GetValue(status);
            if (invoice)
            {
                var query = s.Ar.Invoices.AsNoTracking().AsQueryable();
                if (customerId is not null) query = query.Where(i => i.CustomerId == customerId);
                if (state is not null) query = query.Where(i => i.Status == state);
                return new(await query.OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id).Skip(p.GetValue(offset)).Take(size)
                    .Select(i => new { i.Id, i.Number, i.CustomerId, i.SalesOrderId, i.InvoiceDate, i.DueDate, i.Total, i.Status, i.JournalEntryId }).ToListAsync(ct));
            }
            var receipts = s.Ar.Receipts.AsNoTracking().AsQueryable();
            if (customerId is not null) receipts = receipts.Where(r => r.CustomerId == customerId);
            if (state is not null) receipts = receipts.Where(r => r.Status == state);
            return new(await receipts.OrderBy(r => r.ReceiptDate).ThenBy(r => r.Id).Skip(p.GetValue(offset)).Take(size)
                .Select(r => new { r.Id, r.Number, r.CustomerId, r.ReceiptDate, r.Amount, r.Status, r.JournalEntryId }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);
        foreach (var verb in new[] { "show", "applications" })
        {
            var id = new Argument<Guid>("document-id");
            var command = new Command(verb, $"Inspect {verb}; application balances are derived.") { id };
            BindSales(command, options, false, async (s, p, ct) =>
            {
                object document = invoice ? await s.Invoice(p.GetValue(id), ct) : await s.Receipt(p.GetValue(id), ct);
                if (verb == "show") return new(document);
                var documentId = p.GetValue(id);
                return new(await s.Ar.Applications.AsNoTracking().Where(a => invoice ? a.InvoiceId == documentId : a.ReceiptId == documentId)
                    .OrderBy(a => a.ApplicationDate).ThenBy(a => a.Id).ToListAsync(ct));
            });
            group.Subcommands.Add(command);
        }
    }
}
