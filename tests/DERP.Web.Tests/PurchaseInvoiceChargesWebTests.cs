using System.Net;
using DERP.Configuration;
using DERP.GL;
using DERP.Migrations;
using DERP.ProcureToPay;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task<(string Freight, string Tax)> PurchaseExpenseChoices()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var freight = new Account("PF-" + suffix, "Inbound freight", AccountType.Expense);
        var tax = new Account("PT-" + suffix, "Nonrecoverable tax", AccountType.Expense);
        gl.AddRange(freight, tax); await gl.SaveChangesAsync();
        return (freight.Number, tax.Number);
    }

    [Test]
    public async Task Purchase_invoice_settings_validate_audit_preserve_scope_and_reject_stale_forms()
    {
        var (freight, tax) = await PurchaseExpenseChoices();
        const string path = "/settings/purchase-invoices";
        var html = await Get(path);
        Dictionary<string, string> Values(string version, string freightNumber) => new()
        {
            ["Input.ExpectedVersion"] = version, ["Input.FreightExpense"] = freightNumber,
            ["Input.PurchaseTaxExpense"] = tax
        };
        var version = Hidden(html, "Input.ExpectedVersion");
        using (var csrf = await client.PostAsync(path, new FormUrlEncodedContent(Values(version, freight))))
            Assert.That(csrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        foreach (var invalid in new[] { tax, "MISSING", "1000", "" })
        {
            using var response = await Post(path, Values(version, invalid));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("validation-summary-errors"));
        }
        await using var db = EmailConfiguration();
        await new DerpConfigurationStore(db).SetAsync(new("Unrelated:PurchaseInvoiceTest", "keep", "Development"));
        using (var saved = await Post(path, Values(version, freight))) await AssertRedirect(saved);
        var entries = await db.ConfigurationEntries.AsNoTracking().Where(e => e.EnvironmentName == "Development").ToListAsync();
        var row = entries.Single(e => e.Key == "Purchasing:Accounts:FreightExpense");
        Assert.That(row.Value, Is.EqualTo(freight));
        Assert.That(row.ModifiedBy ?? row.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        Assert.That(entries.Single(e => e.Key == "Unrelated:PurchaseInvoiceTest").Value, Is.EqualTo("keep"));
        using var stale = await Post(path, Values(version, freight));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Get("/settings"), Does.Contain("/settings/purchase-invoices"));
    }

    [Test]
    public async Task Purchase_invoice_charge_settings_enforce_permissions_and_inherited_snapshot_fencing()
    {
        var (freight, tax) = await PurchaseExpenseChoices();
        await using var source = NpgsqlDataSource.Create(connectionString);
        var service = new PurchaseInvoiceChargesSettingsOperations(source, TimeProvider.System, new PostingActor(), new PostingAccess());
        var scope = "PurchaseInvoice-" + Guid.NewGuid().ToString("N");
        await using var db = EmailConfiguration();
        var store = new DerpConfigurationStore(db);
        await store.SetManyAsync([new("Purchasing:Accounts:FreightExpense", freight), new("Purchasing:Accounts:PurchaseTaxExpense", tax)]);
        var first = await service.Read(scope);
        var request = new SavePurchaseInvoiceChargesSettings(first.Version, freight, tax);
        Assert.That(first.Values["Purchasing:Accounts:FreightExpense"].SourceEnvironment, Is.EqualTo(""));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new PurchaseInvoiceChargesSettingsOperations(source, TimeProvider.System,
            new PostingActor(), new PostingAccess("ReadConfiguration")).Read(scope));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => new PurchaseInvoiceChargesSettingsOperations(source, TimeProvider.System,
            new PostingActor(), new PostingAccess("WriteConfiguration")).Save(scope, request));
        await store.SetAsync(new("Purchasing:Accounts:FreightExpense", tax));
        Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.Save(scope, request));
        await store.SetAsync(new("Purchasing:Accounts:FreightExpense", freight));
        var fresh = await service.Read(scope);
        await service.Save(scope, request with { ExpectedVersion = fresh.Version });
        var saved = await service.Read(scope);
        await service.Save(scope, request with { ExpectedVersion = saved.Version });
        Assert.That((await service.Read(scope)).Version, Is.EqualTo(saved.Version));
    }

    [Test]
    public async Task Receive_vendor_invoice_captures_actual_charges_retains_errors_and_reviews_full_bill_before_posting()
    {
        var number = "BILL-" + Guid.NewGuid().ToString("N")[..8];
        await Master("vendors", number, "Billed vendor");
        await Master("items", number, "Billed goods");
        await Master("warehouses", number, "Receiving warehouse");
        await Supplier(number, number, "5");
        var path = await Create("/procure-to-pay/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "2" });
        await OrderAction(path, "Submit");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Already paid"
        });
        await PostFund(payment);
        await OrderAction(path, "AssignPayment", new()
        {
            ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "Bank transfer"
        });
        await OrderAction(path, "Receive", new() { ["Input.Quantity"] = "2", ["Input.WarehouseCode"] = number });
        var html = await Get(path + "?operation=PrepareInvoice");
        Assert.That(html, Does.Contain("Receive vendor invoice").And.Contain("Input.FreightAmount")
            .And.Contain("Input.TaxAmount").And.Contain("/settings/purchase-invoices"));
        var id = Guid.NewGuid().ToString();
        using (var bad = await Post(path, new()
        {
            ["Input.CommandId"] = id, ["Input.Action"] = "PrepareInvoice", ["Input.VendorInvoiceNumber"] = "ACTUAL-" + number,
            ["Input.Date"] = "2026-01-15", ["Input.FreightAmount"] = "-1", ["Input.TaxAmount"] = "1.20"
        }))
        {
            Assert.That(bad.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var returned = await bad.Content.ReadAsStringAsync();
            Assert.That(Hidden(returned, "Input.FreightAmount"), Is.EqualTo("-1"));
            Assert.That(Hidden(returned, "Input.CommandId"), Is.EqualTo(id));
        }
        var target = await OrderAction(path, "PrepareInvoice", new()
        {
            ["Input.CommandId"] = id, ["Input.VendorInvoiceNumber"] = "ACTUAL-" + number,
            ["Input.FreightAmount"] = "3.50", ["Input.TaxAmount"] = "1.20"
        }, stayOnOrder: true);
        html = await Get(target);
        Assert.That(html, Does.Contain("14.70").And.Contain("3.50").And.Contain("1.20")
            .And.Contain("Invoice charges").And.Contain("Review and post"));
        await using var ap = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
        var invoice = await ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == Guid.Parse(id));
        Assert.That(invoice.Total, Is.EqualTo(14.70m));
        Assert.That(invoice.JournalEntryId, Is.Null);
        Assert.That(await Get("/procure-to-pay/invoices/" + id), Does.Contain("Nonrecoverable purchase tax").And.Contain("14.70"));
    }
}
