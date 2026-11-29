using DERP.Abstractions;
using DERP.PaymentTerms;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private async Task CustomerPolicy(string code, decimal limit)
    {
        var settings = await workflow.GetCustomerFinancialSettings(customer.Id);
        await workflow.SetCustomerFinancialSettings(customer.Id, code, limit, settings?.Version);
    }
    private async Task<Guid> CreditSale(decimal amount, bool submit = true)
    {
        var id = Guid.NewGuid();
        await workflow.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await workflow.AddOrderLine(Guid.NewGuid(), id, item.Id, 1, amount);
        if (submit) await workflow.SubmitAndApproveOrder(Guid.NewGuid(), id);
        return id;
    }

    [Test]
    public async Task Prepay_accepts_intent_but_requires_posted_assigned_full_payment_before_shipping()
    {
        await CustomerPolicy("PREPAY", 0);
        var id = await CreditSale(100);
        var warehouse = await SeedShippingStock(2);
        var saleLine = (await workflow.Fulfillment(id)).Lines.Single().OrderLineId;
        await workflow.ScheduleOrderLine(Guid.NewGuid(), id, saleLine, warehouse.Id, Date);
        var selection = new[] { new DERP.OrderToCash.ShippingSelection(saleLine, warehouse.DefaultBinId, 1) };
        var before = await workflow.ExplainAllocateAndShip(id, Date, selection);
        Assert.That(before.Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.That(before.Evaluation.Steps.Single(s => s.Id == "credit").State, Is.EqualTo(DecisionState.Failed));
        var payment = await Pay(100);
        Assert.That((await workflow.CheckOrderCredit(id)).ReleaseAllowed, Is.False, "Unassigned cash is not order funding.");
        var command = Guid.NewGuid();
        await workflow.AssignOrderPayment(command, id, payment.Id, "CreditCard");
        await workflow.AssignOrderPayment(command, id, payment.Id, "CreditCard");
        Assert.That((await workflow.CheckOrderCredit(id)).Funded, Is.EqualTo(100));
        var shipment = await workflow.AllocateAndShipOrder(Guid.NewGuid(), id, Date, selection);
        Assert.That(shipment.Lines.Single().Quantity, Is.EqualTo(1));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1), "Assignment and shipping must not post cash twice.");
        Assert.That((await workflow.OrderHistory(id)).Last().EvidenceJson, Does.Contain("Funded"));
        var invoice = await workflow.PrepareInvoice(Guid.NewGuid(), id, Date);
        Assert.That(invoice.DueDate, Is.EqualTo(Date));
        Assert.That(invoice.DueDateOverridden, Is.False);
        await workflow.PostInvoice(invoice.Id, Date);
        await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, payment.Id, 100, Date);
        Assert.That((await workflow.CheckOrderCredit(id)).Funded, Is.EqualTo(100), "Invoice application must not double-count funding.");
        Assert.That((await workflow.Reconcile(Date)).Difference, Is.Zero);
    }

    [Test]
    public async Task Draft_and_future_dated_cash_do_not_satisfy_prepay_and_defaults_are_materialized()
    {
        var customers = contexts.OfType<DERP.Customers.CustomersDbContext>().Single();
        var newCustomer = new DERP.Customers.Customer("Default PREPAY customer");
        customers.Add(newCustomer); await customers.SaveChangesAsync();
        var defaults = await workflow.GetCustomerFinancialSettings(newCustomer.Id);
        Assert.That(defaults!.DefaultTermId, Is.EqualTo(PaymentTerm.PrepayId));
        Assert.That(defaults.CreditLimit, Is.Zero);
        await CustomerPolicy("PREPAY", 0);
        var id = await CreditSale(100);
        var draft = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 100, "Card transaction pending settlement");
        Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.AssignOrderPayment(Guid.NewGuid(), id, draft.Id, "CreditCard"));
        var future = await workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date.AddDays(1), 100, "Future settled transaction");
        await workflow.PostReceipt(future.Id, Date.AddDays(1));
        await workflow.AssignOrderPayment(Guid.NewGuid(), id, future.Id, "CreditCard");
        Assert.That((await workflow.CheckOrderCredit(id)).Funded, Is.Zero);
        Assert.That((await workflow.CheckOrderCredit(id)).ReleaseAllowed, Is.False);
    }

    [Test]
    public async Task Funding_evidence_failure_rolls_back_assignment_without_reposting_cash_and_sql_retains_success()
    {
        var payment = await Pay(100);
        var command = Guid.NewGuid();
        await Rm.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION sales.fail_funding_history() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'history failure'; END $$;
            CREATE TRIGGER fail_funding_history BEFORE INSERT ON sales.order_operations
            FOR EACH ROW EXECUTE FUNCTION sales.fail_funding_history();
            """);
        Assert.ThrowsAsync<DbUpdateException>(async () =>
            await workflow.AssignOrderPayment(command, order.Id, payment.Id, "CreditCard"));
        Assert.That(await Rm.OrderFunding.CountAsync(), Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(1));
        await Rm.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_funding_history ON sales.order_operations; DROP FUNCTION sales.fail_funding_history();");
        await workflow.AssignOrderPayment(command, order.Id, payment.Id, "CreditCard");
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () =>
            await Rm.Database.ExecuteSqlRawAsync("DELETE FROM receivables.order_funding"));
        Assert.ThrowsAsync<Npgsql.PostgresException>(async () =>
            await Rm.Database.ExecuteSqlRawAsync("TRUNCATE receivables.order_funding"));
        Assert.That(await Rm.OrderFunding.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Credit_counts_existing_commitments_once_and_rechecks_limit_reductions_before_shipping()
    {
        await CustomerPolicy("NET30", 150);
        var denied = await CreditSale(50.01m, submit: false);
        Assert.That((await workflow.SubmitOrder(Guid.NewGuid(), denied)).Outcome, Is.EqualTo("blocked"));
        var exact = await CreditSale(50);
        Assert.That((await workflow.CheckOrderCredit(exact)).Exposure, Is.EqualTo(150));
        var invoice = await Prepare();
        await workflow.PostInvoice(invoice.Id, Date);
        Assert.That((await workflow.CheckOrderCredit(exact)).Exposure, Is.EqualTo(150), "Posting only moves the commitment into AR.");
        await CustomerPolicy("NET30", 149);
        var warehouse = await SeedShippingStock(2);
        var target = (await workflow.Fulfillment(exact)).Lines.Single().OrderLineId;
        Assert.That((await workflow.ExplainAllocateAndShip(exact, Date, [new(target, warehouse.DefaultBinId, 1)])).Evaluation.Outcome, Is.EqualTo("blocked"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.AllocateAndShipOrder(Guid.NewGuid(), exact, Date, [new(target, warehouse.DefaultBinId, 1)]));
    }

    [Test]
    public async Task Assigned_cash_cannot_be_diverted_to_another_order_and_competing_assignments_have_one_winner()
    {
        await CustomerPolicy("PREPAY", 0);
        var first = await CreditSale(100);
        var second = await CreditSale(100);
        var payment = await Pay(100);
        var results = await Task.WhenAll(new[] { first, second }.Select(id => Capture(async () =>
            await workflow.AssignOrderPayment(Guid.NewGuid(), id, payment.Id, "CreditCard"))));
        Assert.That(results.Count(e => e is null), Is.EqualTo(1));
        var assigned = await Rm.OrderFunding.AsNoTracking().SingleAsync();
        var other = assigned.OrderId == first ? second : first;
        var invoice = await workflow.PrepareInvoice(Guid.NewGuid(), other, Date);
        await workflow.PostInvoice(invoice.Id, Date);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await workflow.ApplyReceipt(Guid.NewGuid(), invoice.Id, payment.Id, 1, Date));
        Assert.That(await Rm.Applications.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task Concurrent_credit_acceptance_cannot_overcommit_the_customer()
    {
        await CustomerPolicy("NET30", 160);
        var first = await CreditSale(60, submit: false);
        var second = await CreditSale(60, submit: false);
        var submissions = await Task.WhenAll(workflow.SubmitOrder(Guid.NewGuid(), first), workflow.SubmitOrder(Guid.NewGuid(), second));
        var outcomes = await Task.WhenAll(submissions.Select(s => Capture(async () =>
            await workflow.ApproveOrder(Guid.NewGuid(), s.SalesOrderId, s.OrderVersion, s.Id))));
        Assert.That(outcomes.Count(e => e is null), Is.EqualTo(1));
        Assert.That(outcomes.Count(e => e is OperationBlockedException), Is.EqualTo(1));
    }

    [Test]
    public async Task Terms_are_snapshotted_and_invoice_overrides_do_not_waive_prepayment()
    {
        await CustomerPolicy("PREPAY", 0);
        var id = await CreditSale(100);
        await CustomerPolicy("NET30", 1000);
        var invoice = await workflow.PrepareInvoice(Guid.NewGuid(), id, Date, Date.AddDays(7), paymentTermCode: "NET30");
        Assert.That(invoice.DueDate, Is.EqualTo(Date.AddDays(7)));
        Assert.That(invoice.DueDateOverridden, Is.True);
        Assert.That(invoice.PaymentTermsJson, Does.Contain("NET30"));
        Assert.That((await workflow.CheckOrderCredit(id)).Prepay, Is.True);
        Assert.That((await workflow.CheckOrderCredit(id)).ReleaseAllowed, Is.False);
    }
}

public sealed partial class PurchasingAccountingTests
{
    private async Task VendorPolicy(string code, decimal limit)
    {
        var settings = await workflow.GetVendorFinancialSettings(vendor.Id);
        await workflow.SetVendorFinancialSettings(vendor.Id, code, limit, settings?.Version);
    }
    private async Task<(Guid Id, Guid Line)> CreditPurchase(decimal amount, bool submit = true)
    {
        var po = await workflow.CreatePurchaseOrder(Guid.NewGuid(), vendor.Id, Date);
        await workflow.AddPurchaseOrderLine(Guid.NewGuid(), po.Id, item.Id, 1, amount);
        if (submit) await workflow.SubmitAndApprovePurchaseOrder(Guid.NewGuid(), po.Id);
        return (po.Id, (await workflow.OrderLineage(po.Id)).Lines.Single().OrderLineId);
    }

    [Test]
    public async Task Prepay_PO_requires_its_own_posted_full_payment_and_preserves_application_lineage()
    {
        await VendorPolicy("PREPAY", 0);
        var po = await CreditPurchase(50);
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), po.Id, po.Line, warehouse.Id, Date);
        var selection = new[] { new DERP.ProcureToPay.ReceivingSelection(po.Line, warehouse.DefaultBinId, 1) };
        Assert.That((await workflow.ExplainReceiving(po.Id, Date, selection)).Evaluation.Outcome, Is.EqualTo("blocked"));
        var payment = await Pay(50);
        Assert.That((await workflow.CheckOrderCredit(po.Id)).ReleaseAllowed, Is.False);
        var command = Guid.NewGuid();
        await workflow.AssignOrderPayment(command, po.Id, payment.Id, "CreditCard");
        await workflow.AssignOrderPayment(command, po.Id, payment.Id, "CreditCard");
        await workflow.ReceivePurchaseOrder(Guid.NewGuid(), po.Id, Date, selection);
        var invoice = await workflow.PrepareVendorInvoice(Guid.NewGuid(), po.Id, "PREPAY-1", Date);
        Assert.That(invoice.DueDate, Is.EqualTo(Date));
        Assert.That(invoice.DueDateOverridden, Is.False);
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        await workflow.ApplyVendorPayment(Guid.NewGuid(), invoice.Id, payment.Id, 50, Date);
        Assert.That((await workflow.CheckOrderCredit(po.Id)).Funded, Is.EqualTo(50));
        Assert.That((await workflow.Reconcile(Date)).Difference, Is.Zero);
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.EqualTo(3), "Funding assignment/application do not post additional cash.");
    }

    [Test]
    public async Task Vendor_defaults_are_prepay_and_financial_details_require_their_own_read_permission()
    {
        var vendors = contexts.OfType<DERP.Vendors.VendorsDbContext>().Single();
        var other = new DERP.Vendors.Vendor("Default PREPAY supplier");
        vendors.Add(other); await vendors.SaveChangesAsync();
        var defaults = await workflow.GetVendorFinancialSettings(other.Id);
        Assert.That(defaults!.DefaultTermId, Is.EqualTo(PaymentTerm.PrepayId));
        Assert.That(defaults.CreditLimit, Is.Zero);
        var restricted = Make(new Deny("ReadVendorFinancialSettings"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await restricted.CheckOrderCredit(order.Id));
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await restricted.OrderHistory(order.Id));
        var payment = await workflow.RecordVendorPayment(Guid.NewGuid(), other.Id, Date, 50, "Other supplier card reference");
        await workflow.PostVendorPayment(Guid.NewGuid(), payment.Id, Date);
        Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await workflow.AssignOrderPayment(Guid.NewGuid(), order.Id, payment.Id, "CreditCard"));
    }

    [Test]
    public async Task Supplier_credit_includes_unreceived_and_received_uninvoiced_commitments_once()
    {
        await VendorPolicy("NET30", 100);
        var po = await CreditPurchase(50);
        var tooMuch = await CreditPurchase(.01m, submit: false);
        Assert.ThrowsAsync<OperationBlockedException>(() => workflow.SubmitPurchaseOrder(Guid.NewGuid(), tooMuch.Id));
        Assert.That((await workflow.CheckOrderCredit(po.Id)).Exposure, Is.EqualTo(100));
        await Receive();
        Assert.That((await workflow.CheckOrderCredit(po.Id)).Exposure, Is.EqualTo(100), "Receiving does not extinguish the supplier commitment.");
        var invoice = await Prepare();
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        Assert.That((await workflow.CheckOrderCredit(po.Id)).Exposure, Is.EqualTo(100));
        await VendorPolicy("NET30", 99);
        Assert.That((await workflow.ExplainReceiving(po.Id, Date, [new(po.Line, warehouse.DefaultBinId, 1)])).Evaluation.Outcome, Is.EqualTo("blocked"));
    }

    [Test]
    public async Task Concurrent_supplier_credit_acceptance_cannot_overcommit_and_settings_detect_stale_edits()
    {
        var settings = await workflow.GetVendorFinancialSettings(vendor.Id);
        await VendorPolicy("NET30", 100);
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(async () =>
            await workflow.SetVendorFinancialSettings(vendor.Id, "NET30", 1000, settings!.Version));
        var first = await CreditPurchase(50, submit: false);
        var second = await CreditPurchase(50, submit: false);
        var submissions = await Task.WhenAll(workflow.SubmitPurchaseOrder(Guid.NewGuid(), first.Id), workflow.SubmitPurchaseOrder(Guid.NewGuid(), second.Id));
        async Task<bool> Approve(DERP.Purchasing.PurchaseOperation submission)
        {
            try { await workflow.ApprovePurchaseOrder(Guid.NewGuid(), submission.PurchaseOrderId, submission.OrderVersion, submission.Id); return true; }
            catch (OperationBlockedException) { return false; }
        }
        var outcomes = await Task.WhenAll(submissions.Select(Approve));
        Assert.That(outcomes.Count(accepted => accepted), Is.EqualTo(1));
    }
}
