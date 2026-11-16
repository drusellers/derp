using System.CommandLine;
using DERP.Payables;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Payables()
    {
        var group = new Command("ap", "Expense bills, receipt-matched vendor invoices, payments, settlement and AP inquiry.");
        var options = new PurchasingCliOptions();
        options.AddTo(group);
        group.Subcommands.Add(VendorInvoices(options));
        group.Subcommands.Add(VendorPayments(options));

        var vendorGroup = new Command("vendor", "Vendor subledger inquiry.");
        var vendor = new Argument<string>("number");
        var asOf = Required("--as-of", "Inclusive accounting/application date, yyyy-MM-dd.");
        var statement = new Command("statement", "Open invoices and unapplied payments for a vendor.") { vendor, asOf };
        BindPurchasing(statement, options, false, async (s, p, ct) => new(await s.Workflow.Statement(
            await s.Vendor(p.GetValue(vendor)!, ct), Date(p.GetValue(asOf)!), ct)));
        vendorGroup.Subcommands.Add(statement);
        group.Subcommands.Add(vendorGroup);

        var reconcileDate = Required("--as-of", "Inclusive accounting date, yyyy-MM-dd.");
        var reconcile = new Command("reconcile", "Compare posted invoices minus payments with the configured GL AP account.") { reconcileDate };
        BindPurchasing(reconcile, options, false, async (s, p, ct) => new(await s.Workflow.Reconcile(Date(p.GetValue(reconcileDate)!), ct)), accounts: true);
        group.Subcommands.Add(reconcile);
        return group;
    }

    private Command VendorInvoices(PurchasingCliOptions options)
    {
        var group = new Command("invoice", "Enter expense bills or match received goods; post or cancel explicitly.");
        AddExpenseBillCreation(group, options);
        AddPayablesInquiry(group, options, invoice: true);
        foreach (var preview in new[] { false, true })
        {
            var id = CallerId();
            var order = CallerId("--order");
            var number = Required("--vendor-invoice", "External vendor invoice number; distinct from DERP's document number.");
            var date = Required("--date", "Vendor invoice date, yyyy-MM-dd.");
            var due = new Option<string?>("--due") { Description = "Optional due-date override, yyyy-MM-dd; omitted uses payment terms." };
            var freight = new Option<string?>("--freight") { Description = "Actual vendor-billed freight, at most two decimals; omitted means zero." };
            var tax = new Option<string?>("--tax") { Description = "Actual nonrecoverable purchase tax, at most two decimals; omitted means zero." };
            var term = new Option<string?>("--term") { Description = "Optional invoice payment-term override." };
            var file = new Option<string?>("--file") { Description = "JSON receipt-line/quantity array, '-' for stdin; omitted selects all unreserved received quantities." };
            var command = new Command(preview ? "preview-prepare" : "prepare", "Match exact retained receipt quantities and costs; draft reserves selections.")
                { order, number, date, due, term, file, freight, tax };
            if (!preview) command.Options.Add(id);
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var po = await s.Order(p.GetValue(order), ct);
                var selections = await MatchingLines(p.GetValue(file), ct);
                var invoiceDate = Date(p.GetValue(date)!);
                DateOnly? dueDate = p.GetValue(due) is { } dueValue ? Date(dueValue) : null;
                return preview ? PreviewResult(await s.Workflow.ExplainPreparation(po.Id, p.GetValue(number)!, invoiceDate, dueDate, selections, ct, p.GetValue(term), Amount(p.GetValue(freight) ?? "0"), Amount(p.GetValue(tax) ?? "0")))
                    : new(await s.Workflow.PrepareVendorInvoice(Nonempty(p.GetValue(id)), po.Id, p.GetValue(number)!, invoiceDate, dueDate, selections, ct, p.GetValue(term), Amount(p.GetValue(freight) ?? "0"), Amount(p.GetValue(tax) ?? "0")));
            });
            group.Subcommands.Add(command);
        }
        AddPosting(group, options, invoice: true);
        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("invoice-id");
            var commandId = CallerId("--command-id");
            var reason = Required("--reason", "Cancellation reason.");
            var command = new Command(preview ? "preview-cancel" : "cancel", "Cancel only a draft invoice, releasing receipt reservations; posted invoices are immutable.") { id };
            if (!preview) { command.Options.Add(commandId); command.Options.Add(reason); }
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var document = await s.Invoice(p.GetValue(id), ct);
                if (preview) return PreviewResult(await s.Workflow.ExplainInvoice(document.Id, "CancelDraftVendorInvoice", ct: ct));
                var caller = Nonempty(p.GetValue(commandId));
                await s.Workflow.CancelDraftVendorInvoice(caller, document.Id, p.GetValue(reason)!, ct);
                return new(new { commandId = caller, invoiceId = document.Id, status = "Cancelled" });
            });
            group.Subcommands.Add(command);
        }
        return group;
    }

    private Command VendorPayments(PurchasingCliOptions options)
    {
        var group = new Command("payment", "Draft and post vendor cash payments; applications allocate settlement without another journal.");
        AddPayablesInquiry(group, options, invoice: false);
        var id = CallerId();
        var vendor = Required("--vendor", "Vendor public number.");
        var date = Required("--date", "Payment date, yyyy-MM-dd.");
        var amount = Required("--amount", "Positive amount, at most two decimal places.");
        var reference = Required("--reference", "Payment reference, up to 200 characters.");
        var create = new Command("create", "Record a draft payment; does not transmit money or contact a bank.") { id, vendor, date, amount, reference };
        BindPurchasing(create, options, true, async (s, p, ct) => new(await s.Workflow.RecordVendorPayment(
            Nonempty(p.GetValue(id)), await s.Vendor(p.GetValue(vendor)!, ct), Date(p.GetValue(date)!), Amount(p.GetValue(amount)), p.GetValue(reference)!, ct)));
        group.Subcommands.Add(create);
        AddPosting(group, options, invoice: false);
        foreach (var preview in new[] { false, true })
        {
            var payment = new Argument<Guid>("payment-id");
            var invoice = CallerId("--invoice");
            var application = CallerId();
            var applicationDate = Required("--date", "Application date, yyyy-MM-dd.");
            var applicationAmount = Required("--amount", "Amount to allocate, at most two decimal places.");
            var command = new Command(preview ? "preview-apply" : "apply", "Apply a posted payment to a posted invoice of the same vendor.")
                { payment, invoice, applicationDate, applicationAmount };
            if (!preview) command.Options.Add(application);
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var pay = await s.Payment(p.GetValue(payment), ct);
                var bill = await s.Invoice(p.GetValue(invoice), ct);
                var when = Date(p.GetValue(applicationDate)!);
                var value = Amount(p.GetValue(applicationAmount));
                return preview ? PreviewResult(await s.Workflow.ExplainApplication(bill.Id, pay.Id, value, when, ct))
                    : new(await s.Workflow.ApplyVendorPayment(Nonempty(p.GetValue(application)), bill.Id, pay.Id, value, when, ct));
            });
            group.Subcommands.Add(command);
        }
        return group;
    }

    private void AddPosting(Command group, PurchasingCliOptions options, bool invoice)
    {
        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>(invoice ? "invoice-id" : "payment-id");
            var commandId = CallerId("--command-id");
            var date = Required("--date", "Accounting date, yyyy-MM-dd; on/after source document dates.");
            var version = new Option<Guid?>("--version") { Description = "Optional expected document version from show." };
            var command = new Command(preview ? "validate" : "post", preview ? "Read-only posting decision preview; never reserves or posts." : "Post document and GL journal atomically.") { id, date };
            if (!preview) { command.Options.Add(commandId); command.Options.Add(version); }
            BindPurchasing(command, options, !preview, async (s, p, ct) =>
            {
                var documentId = invoice ? (await s.Invoice(p.GetValue(id), ct)).Id : (await s.Payment(p.GetValue(id), ct)).Id;
                var when = Date(p.GetValue(date)!);
                if (preview) return PreviewResult(invoice ? await s.Workflow.ExplainInvoice(documentId, "PostVendorInvoice", when, ct)
                    : await s.Workflow.ExplainPayment(documentId, when, ct));
                var caller = Nonempty(p.GetValue(commandId));
                var journal = invoice ? await s.Workflow.PostVendorInvoice(caller, documentId, when, ct, p.GetValue(version))
                    : await s.Workflow.PostVendorPayment(caller, documentId, when, ct, p.GetValue(version));
                return new(new { commandId = caller, documentId, journalEntryId = journal, accountingDate = when, status = "Posted" });
            }, accounts: true, invoicePosting: invoice ? p => p.GetValue(id) : null, paymentPosting: !invoice);
            group.Subcommands.Add(command);
        }
    }

    private void AddPayablesInquiry(Command group, PurchasingCliOptions options, bool invoice)
    {
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var status = new Option<DocumentStatus?>("--status");
        var vendor = new Option<string?>("--vendor");
        var list = new Command("list", "List documents by date/UUID; optional vendor and status filters.") { limit, offset, status, vendor };
        BindPurchasing(list, options, false, async (s, p, ct) =>
        {
            var size = Page(p, limit, offset);
            Guid? vendorId = p.GetValue(vendor) is { } number ? await s.Vendor(number, ct) : null;
            var state = p.GetValue(status);
            if (invoice)
            {
                return new(await s.Workflow.ListVendorInvoices(vendorId, state, size, p.GetValue(offset), ct));
            }
            var payments = s.Ap.Payments.AsNoTracking().AsQueryable();
            if (vendorId is not null) payments = payments.Where(i => i.VendorId == vendorId);
            if (state is not null) payments = payments.Where(i => i.Status == state);
            return new(await payments.OrderBy(i => i.PaymentDate).ThenBy(i => i.Id).Skip(p.GetValue(offset)).Take(size)
                .Select(i => new { i.Id, i.Number, i.VendorId, i.PaymentDate, i.Amount, i.Status, i.JournalEntryId }).ToListAsync(ct));
        });
        group.Subcommands.Add(list);
        foreach (var verb in new[] { "show", "history" })
        {
            var id = new Argument<Guid>("document-id");
            var command = new Command(verb, $"Inspect document {verb}.") { id };
            BindPurchasing(command, options, false, async (s, p, ct) =>
            {
                object document = invoice ? await s.Workflow.GetVendorInvoice(p.GetValue(id), ct) : await s.Workflow.GetVendorPayment(p.GetValue(id), ct);
                return verb == "show" ? new(document) : new(await s.Workflow.PayablesHistory(p.GetValue(id), ct));
            });
            group.Subcommands.Add(command);
        }
    }
}
