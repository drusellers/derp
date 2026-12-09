using DERP.Abstractions;
using DERP.Customers;
using DERP.GL;
using DERP.OrderToCash;
using DERP.Receivables;
using DERP.Sales;
using DERP.Tax;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DERP.Accounting.Tests;

public sealed partial class SalesAccountingTests
{
    private sealed record TaxSetup(SalesAccounting Workflow, Guid OrderId, Guid LineId, Guid ShipToId, AccountingAccounts Accounts);
    private async Task<TaxSetup> TaxDraft(ITaxProvider? provider = null, decimal quantity = 3, decimal price = 33.33m)
    {
        var customers = contexts.OfType<CustomersDbContext>().Single();
        var address = new CustomerShipTo(Guid.NewGuid(), customer.Id, "MAIN", new("Receiver", "1 Main St", null, "Austin", "TX", "78701", "US"));
        customers.Add(address); await customers.SaveChangesAsync();
        var payable = new Account("2200", "Sales tax payable", AccountType.Liability);
        var freight = new Account("4100", "Freight revenue", AccountType.Revenue);
        Gl.AddRange(payable, freight); await Gl.SaveChangesAsync();
        var mappings = accounts with { TaxPayable = payable.Id, ShippingRevenue = freight.Id };
        var taxes = provider ?? new StubTaxProvider([new("State", "sales", .05m), new("County", "sales", .0125m)]);
        var wf = new SalesAccounting(source, mappings, new FixedTime(), new Actor(), new AllowOperations(), taxes, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var id = Guid.NewGuid();
        await wf.CreateOrder(Guid.NewGuid(), id, customer.Id, Date);
        await wf.AddOrderLine(Guid.NewGuid(), id, item.Id, quantity, price);
        var lineId = (await wf.OrderLineage(id)).Lines.Single().OrderLineId;
        await wf.SetOrderDelivery(Guid.NewGuid(), id, address.Id, null, 10.01m);
        return new(wf, id, lineId, address.Id, mappings);
    }

    [Test]
    public async Task Customer_exemption_retains_component_rates_and_reason_in_order_evidence()
    {
        var setup = await TaxDraft(new StubTaxProvider([new("State", "sales", .05m), new("City", "sales", .01m)], true,
            [new(customer.Id, "Resale simulation")]));
        await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId);
        var history = await setup.Workflow.TaxHistory(setup.OrderId);
        Assert.That(history.Order.TaxAmount, Is.Zero);
        Assert.That(history.Taxes.All(t => t.TaxableAmount == 0 && t.Amount == 0), Is.True);
        Assert.That(history.Taxes.Select(t => t.Rate).Distinct(), Is.EquivalentTo(new[] { .05m, .01m }));
        Assert.That(history.Calculations.Single().ResponseJson, Does.Contain("Resale simulation"));
        Assert.That((await setup.Workflow.SubmitOrder(Guid.NewGuid(), setup.OrderId)).Outcome, Is.EqualTo("submitted"));
    }

    [Test]
    public async Task Tax_components_provenance_and_header_totals_reconcile_and_are_frozen_after_acceptance()
    {
        var setup = await TaxDraft();
        var blocked = await setup.Workflow.SubmitOrder(Guid.NewGuid(), setup.OrderId);
        Assert.That(blocked.Outcome, Is.EqualTo("blocked"));
        var command = Guid.NewGuid();
        var result = await setup.Workflow.CalculateOrderTax(command, setup.OrderId);
        Assert.That((await setup.Workflow.CalculateOrderTax(command, setup.OrderId)).Id, Is.EqualTo(result.Id));
        var detail = await setup.Workflow.TaxHistory(setup.OrderId);
        Assert.That(detail.Order.Subtotal, Is.EqualTo(99.99m));
        Assert.That(detail.Order.TaxAmount, Is.EqualTo(6.88m));
        Assert.That(detail.Order.Total, Is.EqualTo(116.88m));
        Assert.That(detail.Taxes.Sum(t => t.Amount), Is.EqualTo(detail.Order.TaxAmount));
        Assert.That(detail.Calculations.Single().Simulated, Is.True);
        Assert.That(detail.Calculations.Single().RequestJson, Does.Contain("78701"));
        Assert.That(detail.Calculations.Single().ResponseJson, Does.Contain("State"));
        Assert.That(detail.Order.ShipToId, Is.EqualTo(setup.ShipToId));
        Assert.That((await setup.Workflow.SubmitOrder(Guid.NewGuid(), setup.OrderId)).Outcome, Is.EqualTo("submitted"));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await setup.Workflow.SetOrderDelivery(Guid.NewGuid(), setup.OrderId, setup.ShipToId, null, 20));
    }

    [Test]
    public async Task Deleting_a_tax_referenced_line_is_blocked_without_losing_retained_evidence()
    {
        var setup = await TaxDraft();
        await setup.Workflow.CalculateOrderTax(Guid.NewGuid(), setup.OrderId);
        // Changing terms invalidates the current quote but must not release historical references.
        await setup.Workflow.ChangeOrderLine(Guid.NewGuid(), setup.OrderId, setup.LineId, 4, 33.33m);
        var error = Assert.ThrowsAsync<OperationBlockedException>(async () =>
            await setup.Workflow.RemoveOrderLine(Guid.NewGuid(), setup.OrderId, setup.LineId));
        Assert.That(error!.Evaluation.Steps.Single(s => s.Id == "unreferenced").State, Is.EqualTo(DecisionState.Failed));
        var history = await setup.Workflow.TaxHistory(setup.OrderId);
        Assert.That(history.Calculations, Has.Count.EqualTo(1));
        Assert.That(history.Taxes, Is.Not.Empty);
        Assert.That(await Sales.SalesOrderLines.AnyAsync(l => l.Id == setup.LineId), Is.True);
    }

    [Test]
    public async Task Split_invoices_allocate_jurisdiction_tax_and_freight_once_with_final_penny_remainders_and_GL()
    {
        var s = await TaxDraft();
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId);
        await s.Workflow.SubmitAndApproveOrder(Guid.NewGuid(), s.OrderId);
        var first = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30), new Dictionary<Guid, decimal> { [s.LineId] = 1 });
        var last = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30));
        Assert.That(first.ShippingAmount, Is.EqualTo(3.34m));
        Assert.That(last.ShippingAmount, Is.EqualTo(6.67m));
        Assert.That(first.TaxAmount + last.TaxAmount, Is.EqualTo(6.88m));
        Assert.That(first.Total + last.Total, Is.EqualTo(116.88m));
        Assert.That(first.Taxes.Count, Is.EqualTo(4));
        await s.Workflow.PostInvoice(first.Id, Date); await s.Workflow.PostInvoice(last.Id, Date);
        var postings = await Gl.Postings.ToListAsync();
        Assert.That(postings.Where(p => p.AccountId == s.Accounts.TaxPayable).Sum(p => p.Credit), Is.EqualTo(6.88m));
        Assert.That(postings.Where(p => p.AccountId == s.Accounts.ShippingRevenue).Sum(p => p.Credit), Is.EqualTo(10.01m));
        Assert.That(postings.Where(p => p.AccountId == accounts.Revenue).Sum(p => p.Credit), Is.EqualTo(99.99m));
        Assert.That((await s.Workflow.Reconcile(Date)).Difference, Is.Zero);
        var receipt = await s.Workflow.CreateReceipt(Guid.NewGuid(), customer.Id, Date, 116.88m, "Paid with tax and freight");
        await s.Workflow.PostReceipt(receipt.Id, Date);
        await s.Workflow.ApplyReceipt(Guid.NewGuid(), first.Id, receipt.Id, first.Total, Date);
        await s.Workflow.ApplyReceipt(Guid.NewGuid(), last.Id, receipt.Id, last.Total, Date);
        Assert.That((await s.Workflow.Statement(customer.Id, Date)).Balance, Is.Zero);
    }

    [Test]
    public async Task Cancelled_draft_invoice_releases_charge_allocations_but_keeps_original_provenance()
    {
        var s = await TaxDraft();
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId); await s.Workflow.SubmitAndApproveOrder(Guid.NewGuid(), s.OrderId);
        var cancelled = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30));
        await s.Workflow.CancelDraftInvoice(Guid.NewGuid(), cancelled.Id, "Replace draft");
        var replacement = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30));
        Assert.That(replacement.Total, Is.EqualTo(cancelled.Total));
        Assert.That(replacement.TaxAmount, Is.EqualTo(cancelled.TaxAmount));
        Assert.That(await Rm.InvoiceTaxes.CountAsync(), Is.EqualTo(8));
        await s.Workflow.PostInvoice(replacement.Id, Date);
    }

    [Test]
    public async Task Address_edits_do_not_change_snapshots_and_line_edits_invalidate_tax_while_retaining_history()
    {
        var s = await TaxDraft();
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId);
        var addresses = contexts.OfType<CustomersDbContext>().Single();
        var ship = await addresses.ShipTos.SingleAsync(a => a.Id == s.ShipToId);
        ship.Update("MAIN", new("Changed receiver", "99 Changed St", null, "Dallas", "TX", "75001", "US"), true);
        await addresses.SaveChangesAsync();
        Assert.That((await s.Workflow.TaxHistory(s.OrderId)).Order.ShipToSnapshotJson, Does.Contain("78701"));
        await s.Workflow.ChangeOrderLine(Guid.NewGuid(), s.OrderId, s.LineId, 4, 33.33m);
        var invalid = await s.Workflow.TaxHistory(s.OrderId);
        Assert.That(invalid.Order.CurrentTaxCalculationId, Is.Null); Assert.That(invalid.Order.TaxAmount, Is.Zero);
        Assert.That(invalid.Calculations.Count, Is.EqualTo(1));
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId);
        var updated = await s.Workflow.TaxHistory(s.OrderId);
        Assert.That(updated.Calculations.Count, Is.EqualTo(2));
        Assert.That(updated.Taxes.Where(t => t.CalculationId == updated.Order.CurrentTaxCalculationId).Sum(t => t.Amount), Is.EqualTo(updated.Order.TaxAmount));
    }

    private sealed class CallbackTax(Func<TaxRequest, Task<TaxResult>> action) : ITaxProvider
    { public int Calls { get; private set; } public async Task<TaxResult> Calculate(TaxRequest r, CancellationToken ct = default) { Calls++; return await action(r); } }

    [Test]
    public async Task Provider_failure_is_not_zero_tax_and_late_responses_cannot_overwrite_changed_orders()
    {
        Guid orderId = default; Guid lineId = default;
        var provider = new CallbackTax(async request =>
        {
            await workflow.ChangeOrderLine(Guid.NewGuid(), orderId, lineId, 4, 50);
            return await new StubTaxProvider([new("State", "sales", .1m)]).Calculate(request);
        });
        var s = await TaxDraft(provider); orderId = s.OrderId; lineId = s.LineId;
        Assert.ThrowsAsync<OperationBlockedException>(async () => await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId));
        Assert.That(provider.Calls, Is.EqualTo(1));
        Assert.That((await s.Workflow.TaxHistory(s.OrderId)).Calculations, Is.Empty);
        var failing = new SalesAccounting(source, s.Accounts, new FixedTime(), new Actor(), new AllowOperations(),
            new CallbackTax(_ => throw new InvalidOperationException("provider unavailable")), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        Assert.ThrowsAsync<TaxProviderException>(async () => await failing.CalculateOrderTax(Guid.NewGuid(), s.OrderId));
        Assert.That((await failing.TaxHistory(s.OrderId)).Order.CurrentTaxCalculationId, Is.Null);
    }

    [Test]
    public async Task Wrong_customer_addresses_and_wrong_GL_types_are_blocked_and_evidence_is_retained_by_SQL()
    {
        var s = await TaxDraft();
        var customers = contexts.OfType<CustomersDbContext>().Single();
        var other = new Customer("Other"); customers.Add(other); await customers.SaveChangesAsync();
        var address = new CustomerShipTo(Guid.NewGuid(), other.Id, "OTHER", new("Other", "2 Main St", null, "Austin", "TX", "78701", "US"));
        customers.Add(address); await customers.SaveChangesAsync();
        Assert.ThrowsAsync<OperationBlockedException>(async () => await s.Workflow.SetOrderDelivery(Guid.NewGuid(), s.OrderId, address.Id, null, 0));
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId); await s.Workflow.SubmitAndApproveOrder(Guid.NewGuid(), s.OrderId);
        var invoice = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30));
        Assert.ThrowsAsync<OperationBlockedException>(async () => await workflow.PostInvoice(invoice.Id, Date));
        Assert.That(await Gl.JournalEntries.CountAsync(), Is.Zero);
        await using var connection = await source.OpenConnectionAsync();
        await using (var foreignAddress = new NpgsqlCommand($"UPDATE sales.sales_orders SET ship_to_id = '{address.Id}' WHERE id = '{s.OrderId}'", connection))
            Assert.That(Assert.ThrowsAsync<PostgresException>(async () => await foreignAddress.ExecuteNonQueryAsync())!.SqlState, Is.EqualTo("23503"));
        foreach (var sql in new[] { "UPDATE sales.sales_orders_tax SET amount = amount + 1", "DELETE FROM sales.sales_order_tax_calculations", "TRUNCATE receivables.invoice_taxes" })
        { await using var cmd = new NpgsqlCommand(sql, connection); Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync()); }
        await using var corrupt = new NpgsqlCommand($"UPDATE sales.sales_orders SET tax_amount = tax_amount + 1, total = total + 1 WHERE id = '{s.OrderId}'", connection);
        Assert.ThrowsAsync<PostgresException>(async () => await corrupt.ExecuteNonQueryAsync());
    }

    [Test]
    public async Task Tax_migration_upgrades_existing_documents_without_inventing_tax_or_addresses()
    {
        var invoice = await Prepare();
        var rmMigrator = Rm.GetService<IMigrator>(); var salesMigrator = Sales.GetService<IMigrator>();
        await rmMigrator.MigrateAsync(Rm.Database.GetMigrations().Single(m => m.EndsWith("_InvoiceCancellation")));
        await salesMigrator.MigrateAsync(Sales.Database.GetMigrations().Single(m => m.EndsWith("_SalesFulfillment")));
        await salesMigrator.MigrateAsync(); await rmMigrator.MigrateAsync();
        var migratedOrder = await Sales.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        var migratedInvoice = await Rm.Invoices.AsNoTracking().SingleAsync(i => i.Id == invoice.Id);
        Assert.That(migratedOrder.Subtotal, Is.EqualTo(100)); Assert.That(migratedOrder.Total, Is.EqualTo(100));
        Assert.That(migratedOrder.ShipToId, Is.Null); Assert.That(migratedOrder.TaxRequired, Is.False);
        Assert.That(migratedInvoice.Subtotal, Is.EqualTo(100)); Assert.That(migratedInvoice.TaxAmount, Is.Zero);
        Assert.That(migratedInvoice.Total, Is.EqualTo(100));
    }

    private sealed class DenyTax : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != "CalculateOrderTax"); }

    [Test]
    public async Task Tax_permissions_are_checked_before_provider_calls_and_on_successful_command_replay()
    {
        var provider = new CallbackTax(r => StubTaxProvider.FromJson(null).Calculate(r));
        var s = await TaxDraft(provider);
        var denied = new SalesAccounting(source, s.Accounts, new FixedTime(), new Actor(), new DenyTax(), provider, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        var command = Guid.NewGuid();
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.CalculateOrderTax(command, s.OrderId));
        Assert.That(provider.Calls, Is.Zero);
        await s.Workflow.CalculateOrderTax(command, s.OrderId);
        Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await denied.CalculateOrderTax(command, s.OrderId));
        Assert.That(provider.Calls, Is.EqualTo(1));
    }

    [Test]
    public async Task Concurrent_invoice_preparation_cannot_allocate_more_tax_or_freight_than_the_order()
    {
        var s = await TaxDraft();
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId); await s.Workflow.SubmitAndApproveOrder(Guid.NewGuid(), s.OrderId);
        var invoices = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30), new Dictionary<Guid, decimal> { [s.LineId] = 1 })));
        var last = await s.Workflow.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30));
        Assert.That(invoices.Sum(i => i.TaxAmount) + last.TaxAmount, Is.EqualTo(6.88m));
        Assert.That(invoices.Sum(i => i.ShippingAmount) + last.ShippingAmount, Is.EqualTo(10.01m));
    }

    [Test]
    public async Task Invalid_provider_results_do_not_replace_tax_and_unsafe_penny_splits_are_explained()
    {
        var provider = new CallbackTax(_ => Task.FromResult(new TaxResult("bad", "1", "bad", false, [], "{}")));
        var s = await TaxDraft(provider, quantity: 2, price: .005m);
        Assert.ThrowsAsync<TaxProviderException>(async () => await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId));
        Assert.That((await s.Workflow.TaxHistory(s.OrderId)).Calculations, Is.Empty);
        var valid = new SalesAccounting(source, s.Accounts, new FixedTime(), new Actor(), new AllowOperations(), StubTaxProvider.FromJson(null), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        await valid.CalculateOrderTax(Guid.NewGuid(), s.OrderId); await valid.SubmitAndApproveOrder(Guid.NewGuid(), s.OrderId);
        var preview = await valid.ExplainPreparation(s.OrderId, new Dictionary<Guid, decimal> { [s.LineId] = 1 });
        Assert.That(preview.DefinitionVersion, Is.EqualTo(2));
        Assert.That(preview.Evaluation.Steps.Single(p => p.Id == "rounding").State, Is.EqualTo(DecisionState.Failed));
        Assert.That((await valid.PrepareInvoice(Guid.NewGuid(), s.OrderId, Date, Date.AddDays(30))).Subtotal, Is.EqualTo(.01m));
    }

    [Test]
    public async Task Tax_evidence_failure_rolls_back_header_and_component_rows_and_successful_retry_is_stable()
    {
        var provider = new CallbackTax(r => new StubTaxProvider([new("State", "sales", .1m)]).Calculate(r));
        var s = await TaxDraft(provider);
        await using var connection = await source.OpenConnectionAsync();
        await using (var fail = new NpgsqlCommand("""
            CREATE FUNCTION sales.fail_tax_record() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW.operation = 'CalculateOrderTax' THEN RAISE EXCEPTION 'injected failure'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_tax_record BEFORE INSERT ON sales.order_operations FOR EACH ROW EXECUTE FUNCTION sales.fail_tax_record();
            """, connection)) await fail.ExecuteNonQueryAsync();
        var command = Guid.NewGuid();
        Assert.ThrowsAsync<DbUpdateException>(async () => await s.Workflow.CalculateOrderTax(command, s.OrderId));
        var detail = await s.Workflow.TaxHistory(s.OrderId);
        Assert.That(detail.Calculations, Is.Empty); Assert.That(detail.Taxes, Is.Empty); Assert.That(detail.Order.CurrentTaxCalculationId, Is.Null);
        await using (var cleanup = new NpgsqlCommand("DROP TRIGGER fail_tax_record ON sales.order_operations; DROP FUNCTION sales.fail_tax_record();", connection)) await cleanup.ExecuteNonQueryAsync();
        await s.Workflow.CalculateOrderTax(command, s.OrderId);
        var calls = provider.Calls;
        await s.Workflow.CalculateOrderTax(command, s.OrderId);
        Assert.That(provider.Calls, Is.EqualTo(calls), "A successful command retry never calls the provider again.");
    }

    [Test]
    public async Task Non_taxable_shipping_is_explicit_and_zero_rate_results_still_have_provenance()
    {
        var s = await TaxDraft(new StubTaxProvider([new("State", "sales", .1m)], false));
        await s.Workflow.CalculateOrderTax(Guid.NewGuid(), s.OrderId);
        var detail = await s.Workflow.TaxHistory(s.OrderId);
        Assert.That(detail.Order.TaxAmount, Is.EqualTo(10m));
        Assert.That(detail.Taxes.Single(t => t.SalesOrderLineId is null).TaxableAmount, Is.Zero);
        var zero = new SalesAccounting(source, s.Accounts, new FixedTime(), new Actor(), new AllowOperations(), StubTaxProvider.FromJson(null), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new Actor()));
        await zero.CalculateOrderTax(Guid.NewGuid(), s.OrderId);
        Assert.That((await zero.TaxHistory(s.OrderId)).Order.TaxAmount, Is.Zero);
        Assert.That((await zero.TaxHistory(s.OrderId)).Calculations.Count, Is.EqualTo(2));
    }
}
