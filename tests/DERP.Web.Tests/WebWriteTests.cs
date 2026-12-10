using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.GL;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed partial class WebWriteTests
{
    private string connectionString = null!;
    private DerpWebApiTests.DerpWebApplicationFactory factory = null!;
    private HttpClient client = null!;
    private bool processHintsEnabled;

    [SetUp]
    public async Task SetUp()
    {
        processHintsEnabled = true;
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_web_writes_" + Guid.NewGuid().ToString("N") };
        connectionString = settings.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connectionString);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            await DERP.Testing.AccountingPeriodTestSetup.CreateYear(connectionString);
            var gl = contexts.OfType<GlDbContext>().Single();
            gl.AddRange(new Account("1000", "Cash", AccountType.Asset), new Account("1100", "AR", AccountType.Asset),
                new Account("1200", "Inventory", AccountType.Asset), new Account("2000", "AP", AccountType.Liability),
                new Account("2100", "Received not invoiced", AccountType.Liability), new Account("4000", "Revenue", AccountType.Revenue));
            await gl.SaveChangesAsync();
        }
        finally { foreach (var context in contexts) await context.DisposeAsync(); }
        factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString,
            ["Test:PersistedWorkspaceNavigation"] = "true",
            ["Processes:Enabled"] = "true",
            ["Sales:Accounts:Receivables"] = "1100", ["Sales:Accounts:Revenue"] = "4000", ["Sales:Accounts:Cash"] = "1000",
            ["Purchasing:Accounts:Inventory"] = "1200", ["Purchasing:Accounts:ReceivedNotInvoiced"] = "2100",
            ["Purchasing:Accounts:Payables"] = "2000", ["Purchasing:Accounts:Cash"] = "1000",
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [TearDown]
    public async Task TearDown()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (connectionString is not null)
        {
            await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
            await db.Database.EnsureDeletedAsync(); // Only the uniquely generated database above.
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("0")]
    [TestCase("12.3456")]
    public async Task Sales_line_price_distinguishes_omitted_blank_zero_and_override(string? price)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customerNumber = "PRICE-C-" + suffix;
        var itemNumber = "PRICE-I-" + suffix;
        await Master("customers", customerNumber, "Default price customer");
        await Master("items", itemNumber, "Default price item");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = customerNumber, ["Input.Date"] = "2026-01-15",
        });
        var html = await Get(sale);
        Assert.That(Hidden(html, "Input.Price", required: false), Is.Empty);
        using (var malformed = await Post(sale, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "AddLine",
            ["Input.ItemNumber"] = itemNumber, ["Input.Quantity"] = "2", ["Input.Price"] = "not-a-price",
        }))
            Assert.That(await malformed.Content.ReadAsStringAsync(), Does.Contain("not-a-price"));
        var values = new Dictionary<string, string> { ["Input.ItemNumber"] = itemNumber, ["Input.Quantity"] = "2" };
        if (price is not null) values["Input.Price"] = price;
        await OrderAction(sale, "AddLine", values);
        await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        var id = Guid.Parse(sale.Split('/').Last());
        var line = await db.SalesOrderLines.SingleAsync(l => l.SalesOrderId == id);
        Assert.That(line.UnitPrice, Is.EqualTo(string.IsNullOrEmpty(price) ? 5m : decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));
        var editHtml = await Get(sale);
        var priceField = Regex.Match(editHtml, """<input(?=[^>]*name="Input.Price")[^>]*>""").Value;
        Assert.That(priceField, Is.Not.Empty);
        Assert.That(priceField, Does.Not.Contain("required"));
        var edit = new Dictionary<string, string>
        {
            ["Input.LineId"] = line.Id.ToString(), ["Input.Quantity"] = "3",
        };
        if (price is not null) edit["Input.Price"] = price;
        await OrderAction(sale, "ChangeLine", edit);
        var updated = await db.SalesOrderLines.AsNoTracking().SingleAsync(l => l.Id == line.Id);
        Assert.That(updated.Quantity, Is.EqualTo(3));
        Assert.That(updated.UnitPrice, Is.EqualTo(string.IsNullOrEmpty(price) ? 5m : decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Test]
    public async Task Sales_order_rows_support_update_delete_replay_and_draft_only_controls()
    {
        await Master("customers", "EDIT-C", "Line editing customer");
        await Master("items", "EDIT-I", "Line editing item");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "EDIT-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "EDIT-I", ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        var html = await Get(sale);
        Assert.That(html, Does.Contain("Update line 1").And.Contain("Confirm delete line 1"));
        var lineId = Hidden(html, "Input.LineId");
        await OrderAction(sale, "ChangeLine", new()
        {
            ["Input.LineId"] = lineId, ["Input.Quantity"] = "3", ["Input.Price"] = "12.5",
        });
        await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        var id = Guid.Parse(sale.Split('/').Last());
        Assert.That(await db.SalesOrders.Where(o => o.Id == id).Select(o => o.Total).SingleAsync(), Is.EqualTo(37.5m));
        using (var invalid = await Post(sale, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "ChangeLine",
            ["Input.LineId"] = lineId, ["Input.Quantity"] = "0", ["Input.Price"] = "12.5",
        }))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("Blocked operation"));
        }
        var deleteCommand = Guid.NewGuid().ToString();
        for (var i = 0; i < 2; i++)
            await OrderAction(sale, "RemoveLine", new() { ["Input.CommandId"] = deleteCommand, ["Input.LineId"] = lineId });
        Assert.That(await db.SalesOrderLines.AnyAsync(l => l.SalesOrderId == id), Is.False);
        Assert.That(await db.SalesOrders.Where(o => o.Id == id).Select(o => o.Total).SingleAsync(), Is.Zero);
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "EDIT-I", ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        Assert.That(await Get(sale), Does.Not.Contain("Confirm delete line").And.Not.Contain("Update line"));
        using var blocked = await Post(sale, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "RemoveLine", ["Input.LineNumber"] = "1",
        });
        Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("Blocked operation"));
        Assert.That(await db.SalesOrderLines.CountAsync(l => l.SalesOrderId == id), Is.EqualTo(1));
    }

    [TestCase("customers")]
    [TestCase("vendors")]
    public async Task Third_party_contact_forms_disable_profile_autofill_on_create_edit_and_validation_errors(string kind)
    {
        var createPath = $"/master-data/{kind}/new";
        var create = await Get(createPath);
        AssertContactForm(create);
        var editPath = await Master(kind, "AUTOCOMPLETE-" + kind.ToUpperInvariant(), "Autocomplete contact");
        AssertContactForm(await Get(editPath));
        // Cover the /new?id=... edit URL generated by the existing route alias as well.
        var id = Regex.Match(editPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value;
        AssertContactForm(await Get(createPath + "?id=" + id));
        using var invalid = await PostNew(createPath, new() { ["Input.Name"] = "", ["Input.IsActive"] = "true" });
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        AssertContactForm(await invalid.Content.ReadAsStringAsync());
    }

    private static void AssertContactForm(string html)
    {
        var forms = Regex.Matches(html, @"<form\b[^>]*>");
        Assert.That(forms, Is.Not.Empty);
        foreach (Match form in forms) Assert.That(form.Value, Does.Contain("autocomplete=\"off\""));
        string Input(string name) => Regex.Match(html, "<input(?=[^>]*name=\"" + Regex.Escape(name) + "\")[^>]*>").Value;
        foreach (var field in new[] { "Input.Number", "Input.Name", "Input.ContactName", "Input.Email", "Input.Phone" })
            Assert.That(Input(field), Does.Contain("autocomplete=\"off\""), field);
        Assert.That(Input("Input.Email"), Does.Contain("type=\"email\""));
        Assert.That(Input("Input.Phone"), Does.Contain("type=\"tel\""));
        Assert.That(html, Does.Not.Contain("autocomplete=\"name\"").And.Not.Contain("autocomplete=\"organization\""));
    }

    [Test]
    public async Task Gl_can_create_accounts_append_validate_and_post_but_not_edit_posted_journals()
    {
        var accountPath = await Create("/finance/accounts/new", new()
        {
            ["Input.Number"] = "1010", ["Input.Name"] = "Web cash", ["Input.Type"] = "0", ["Input.IsActive"] = "true",
        });
        var edit = await Get(accountPath + "/edit");
        using var changed = await Post(accountPath + "/edit", new()
        {
            ["Input.Number"] = "1010", ["Input.Name"] = "Renamed web cash", ["Input.Type"] = "0", ["Input.IsActive"] = "true",
            ["Input.Version"] = Hidden(edit, "Input.Version"),
        });
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var path = await Create("/finance/journals/new", new()
        {
            ["Input.Description"] = "Manual web journal", ["Input.Date"] = "2026-01-15",
        });
        await Append(path, "1010", "12.34", "0");
        var unbalanced = await Get(path);
        Assert.That(unbalanced, Does.Contain("equal debits and credits"));
        using (var rejected = await Post(path + "?handler=Post", new() { ["version"] = Hidden(unbalanced, "version") }))
            Assert.That(await rejected.Content.ReadAsStringAsync(), Does.Contain("equal debits and credits"));
        await Append(path, "4000", "0", "12.34");
        var html = await Get(path);
        using var posted = await Post(path + "?handler=Post", new() { ["version"] = Hidden(html, "version") });
        Assert.That(posted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var postedHtml = await Get(path);
        Assert.Multiple(() =>
        {
            Assert.That(postedHtml, Does.Contain(FixtureAuthentication.ActorId));
            Assert.That(postedHtml, Does.Contain("immutable"));
            Assert.That(postedHtml, Does.Not.Contain("Append posting"));
        });
        using var illegal = await Post(path + "?handler=Add", new()
        {
            ["version"] = Hidden(html, "version"), ["accountNumber"] = "1010", ["debit"] = "1", ["credit"] = "0",
        });
        Assert.That(illegal.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var id = Guid.Parse(path.Split('/').Last());
        var journal = await db.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(journal.Status, Is.EqualTo(JournalEntryStatus.Posted));
            Assert.That(journal.Postings.Count, Is.EqualTo(2));
            Assert.That(journal.CreatedBy, Is.EqualTo(FixtureAuthentication.ActorId));
        });
    }

    [TestCase("customers")]
    [TestCase("vendors")]
    [TestCase("warehouses")]
    public async Task Shared_masters_support_auto_numbers_rename_deactivate_and_stale_edit_detection(string kind)
    {
        var path = await Master(kind, null, "Created " + kind);
        var original = await Get(path);
        var number = Hidden(original, "Input.Number");
        var version = Hidden(original, "Input.Version");
        var values = new Dictionary<string, string>
        {
            ["Input.Number"] = number, ["Input.Name"] = "Changed " + kind, ["Input.Version"] = version,
            ["Input.IsActive"] = "false", ["Input.ContactName"] = "Contact", ["Input.Email"] = "person@example.com",
        };
        using var saved = await Post(path, values);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var html = await Get(path);
        Assert.That(html, Does.Contain("Changed " + kind));
        using var stale = await Post(path, values);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Item_stocking_unit_is_immutable_and_price_precision_is_not_silently_rounded()
    {
        var path = await Master("items", "PRECISE", "Precision item") + "/edit";
        var html = await Get(path);
        var values = new Dictionary<string, string>
        {
            ["Input.Number"] = "PRECISE", ["Input.Name"] = "Precision item", ["Input.StockingUnit"] = "BOX",
            ["Input.StandardPrice"] = "1.2345", ["Input.Version"] = Hidden(html, "Input.Version"),
        };
        using var invalidUnit = await Post(path, values);
        Assert.That(await invalidUnit.Content.ReadAsStringAsync(), Does.Contain("Stocking unit cannot be changed"));
        values["Input.StockingUnit"] = "EA";
        values["Input.StandardPrice"] = "1.23456";
        using var invalidPrice = await Post(path, values);
        Assert.That(await invalidPrice.Content.ReadAsStringAsync(), Does.Contain("without rounding"));
    }

    [Test]
    public async Task Duplicate_master_keys_render_form_feedback_and_customer_ranked_search_works()
    {
        await Master("customers", "SEARCHABLE", "Searchable partner");
        using var duplicate = await PostNew("/master-data/customers/new", new()
        {
            ["Input.Number"] = "SEARCHABLE", ["Input.Name"] = "Duplicate", ["Input.IsActive"] = "true",
        });
        Assert.That(await duplicate.Content.ReadAsStringAsync(), Does.Contain("already in use"));
        var search = await Get("/master-data/customers?Search=Searchable");
        Assert.That(search, Does.Contain("Searchable partner"));
    }

    [Test]
    public async Task Browser_writes_require_antiforgery_tokens()
    {
        using var response = await client.PostAsync("/finance/journals/new", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Date"] = "2026-01-15", ["Input.Description"] = "No CSRF token",
        }));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private async Task AssertPaymentOption(string order, string payment, bool available)
    {
        var html = await Get(order + "?operation=AssignPayment");
        var select = Regex.Match(html, "<select[^>]*name=\"Input.PaymentId\"[^>]*>[\\s\\S]*?</select>").Value;
        Assert.That(select, Is.Not.Empty, "Payment selection must be a dropdown.");
        var option = $"value=\"{payment.Split('/').Last()}\"";
        Assert.That(select.Contains(option), Is.EqualTo(available));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Browser_can_execute_purchase_to_pay_then_order_to_cash_with_source_journals(bool guidedProcesses)
    {
        processHintsEnabled = guidedProcesses;
        await using var configuredFactory = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Processes:Enabled"] = guidedProcesses.ToString() })));
        client.Dispose();
        client = configuredFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.That((await client.GetAsync("/processes")).StatusCode, Is.EqualTo(guidedProcesses ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        await Master("customers", "FLOW-C", "Flow customer");
        await Master("vendors", "FLOW-V", "Flow vendor");
        await Master("items", "FLOW-I", "Flow item");
        await Supplier("FLOW-V", "FLOW-I", "10");
        await Master("warehouses", "FLOW-L", "Flow warehouse");
        var purchase = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-V", ["Input.Date"] = "2026-01-15",
        });
        await AssertLearningHint(purchase, "Add the first agreed purchase line");
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = "FLOW-I", ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await AssertLearningHint(purchase, "Review the draft, then submit", "Submit");
        await OrderAction(purchase, "Submit");
        await AssertLearningHint(purchase, "Fund the PREPAY order before receiving");
        if (guidedProcesses) Assert.That(await Get(purchase), Does.Contain("finance=RecordCash").And.Contain("#order-workspace"));
        var paymentForm = await Get("/procure-to-pay/payments/new?sourceOrderId=" + purchase.Split('/').Last());
        Assert.That(Hidden(paymentForm, "Input.PartnerNumber"), Is.EqualTo("FLOW-V"));
        Assert.That(decimal.Parse(Hidden(paymentForm, "Input.Amount"), System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(20m));
        Assert.That(Hidden(paymentForm, "Input.Reference"), Does.StartWith("PO "));
        using (var missingOrder = await client.GetAsync("/procure-to-pay/payments/new?sourceOrderId=" + Guid.NewGuid()))
            Assert.That(missingOrder.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await OrderAction(purchase, "Schedule");
        var scheduledPurchase = await Get(purchase);
        Assert.That(scheduledPurchase, Does.Match("href=\"/warehouse/warehouses/[^\"]+\"[^>]*>FLOW-L"));
        Assert.That(scheduledPurchase, Does.Match("href=\"/master-data/vendors/[^\"]+\"[^>]*>Flow vendor"));
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-V", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "20", ["Input.Reference"] = "Vendor card transaction",
        });
        await AssertPaymentOption(purchase, payment, available: false);
        await PostFund(payment);
        await AssertPaymentOption(purchase, payment, available: true);
        await AssertLearningHint(purchase, "Fund the PREPAY order before receiving");
        await OrderAction(purchase, "AssignPayment", new() { ["Input.PaymentId"] = payment.Split('/').Last(), ["Input.PaymentMethod"] = "CreditCard" });
        await AssertPaymentOption(purchase, payment, available: false);
        await AssertLearningHint(purchase, "Receive goods when they arrive", "Receive");
        // Retrying the same receive command does not duplicate stock or accrual journals.
        var receiveId = Guid.NewGuid().ToString();
        await OrderAction(purchase, "Receive", new() { ["Input.CommandId"] = receiveId, ["Input.Quantity"] = "2" });
        await OrderAction(purchase, "Receive", new() { ["Input.CommandId"] = receiveId, ["Input.Quantity"] = "2" });
        await AssertLearningHint(purchase, "Receive the vendor");
        var vendorInvoice = await OrderAction(purchase, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "V-FLOW-1" });
        await AssertLearningHint(purchase, "Review the matched vendor invoice");
        await AssertLearningHint(vendorInvoice, "Review and post the draft bill", "Post");
        await AssertInvoiceOperationForms(vendorInvoice, sales: false);
        var cancelForm = OperationFormHtml(await Get(vendorInvoice + "?operation=Cancel"), "invoice-operation-title");
        using (var cancelled = await Post(vendorInvoice, new()
        {
            ["Input.CommandId"] = Hidden(cancelForm, "Input.CommandId"), ["Input.Action"] = "Cancel", ["Input.Reason"] = "Replace draft",
        })) await AssertRedirect(cancelled);
        Assert.That(await Get(vendorInvoice), Does.Contain("Cancelled"));
        await AssertLearningHint(vendorInvoice, "Return to the source order");
        vendorInvoice = await OrderAction(purchase, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "V-FLOW-2" });
        await InvoiceAction(vendorInvoice, "Post");
        if (guidedProcesses) await AssertGuidedStep(purchase, "apply", DERP.Processes.StepCompletion.NotStarted, DERP.Processes.StepReadiness.Available);
        await AssertLearningHint(vendorInvoice, "Match posted vendor payment to the invoice", "Apply");
        var paymentNumber = await FundNumber(payment);
        await InvoiceAction(vendorInvoice, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "5" });
        if (guidedProcesses)
        {
            await AssertGuidedStep(purchase, "apply", DERP.Processes.StepCompletion.Partial, DERP.Processes.StepReadiness.Available);
            await AssertGuidedStep(purchase, "close", DERP.Processes.StepCompletion.NotStarted, DERP.Processes.StepReadiness.Available);
        }
        await AssertLearningHint(vendorInvoice, "Match posted vendor payment to the invoice", "Apply");
        await InvoiceAction(vendorInvoice, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "15" });
        await AssertLearningHint(vendorInvoice, "This invoice is settled");
        await AssertLearningHint(purchase, "Consider closing the purchase order", "Close");
        await OrderAction(purchase, "Close");
        await AssertLearningHint(purchase, "Purchasing is complete for this order");

        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-C", ["Input.Date"] = "2026-01-15",
        });
        await AssertLearningHint(sale, "Add the first agreed line");
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "FLOW-I", ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
        await AssertLearningHint(sale, "Set delivery addresses and freight");
        await OrderAction(sale, "Submit");
        await AssertLearningHint(sale, "Fund the PREPAY order before shipping");
        if (guidedProcesses) Assert.That(await Get(sale), Does.Contain("finance=RecordCash").And.Contain("#order-workspace"));
        var receiptForm = await Get("/order-to-cash/receipts/new?sourceOrderId=" + sale.Split('/').Last());
        var customerSelect = Regex.Match(receiptForm, "<select[^>]*name=\"Input.PartnerNumber\"[^>]*>[\\s\\S]*?</select>").Value;
        Assert.That(customerSelect, Does.Contain("value=\"FLOW-C\""));
        Assert.That(customerSelect, Does.Match("<option[^>]*selected=\"selected\"[^>]*value=\"FLOW-C\"|<option[^>]*value=\"FLOW-C\"[^>]*selected=\"selected\""));
        Assert.That(decimal.Parse(Hidden(receiptForm, "Input.Amount"), System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(40m));
        Assert.That(Hidden(receiptForm, "Input.Reference"), Does.StartWith("SO "));
        await OrderAction(sale, "Schedule");
        var receipt = await Create("/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-C", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "40", ["Input.Reference"] = "Customer card transaction",
        });
        await AssertPaymentOption(sale, receipt, available: false);
        await PostFund(receipt);
        await AssertPaymentOption(sale, receipt, available: true);
        await AssertLearningHint(sale, "Fund the PREPAY order before shipping");
        await OrderAction(sale, "AssignPayment", new() { ["Input.PaymentId"] = receipt.Split('/').Last(), ["Input.PaymentMethod"] = "CreditCard" });
        await AssertPaymentOption(sale, receipt, available: false);
        await AssertLearningHint(sale, "Ship the remaining quantities", "Ship");
        await OrderAction(sale, "Ship", new() { ["Input.Quantity"] = "2" });
        await AssertLearningHint(sale, "Prepare the remaining bill", "PrepareInvoice");
        var invoice = await OrderAction(sale, "PrepareInvoice");
        await AssertLearningHint(sale, "Review the prepared invoice");
        await AssertLearningHint(invoice, "Review and post the draft bill", "Post");
        await AssertInvoiceOperationForms(invoice, sales: true);
        await InvoiceAction(invoice, "Post");
        await AssertLearningHint(invoice, "Match posted customer cash to the invoice", "Apply");
        var receiptNumber = await FundNumber(receipt);
        async Task<string> ReceiptOptions() => Regex.Match(await Get(invoice + "?operation=Apply"),
            "<select[^>]*name=\"Input.ReceiptNumber\"[^>]*>[\\s\\S]*?</select>").Value;
        Assert.That(await ReceiptOptions(), Does.Contain("value=\"" + receiptNumber + "\"").And.Contain("40.00 available"));
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = receiptNumber, ["Input.Amount"] = "10" });
        if (guidedProcesses)
        {
            await AssertGuidedStep(sale, "apply", DERP.Processes.StepCompletion.Partial, DERP.Processes.StepReadiness.Available);
            await AssertGuidedStep(sale, "close", DERP.Processes.StepCompletion.NotStarted, DERP.Processes.StepReadiness.Available);
        }
        await AssertLearningHint(invoice, "Match posted customer cash to the invoice", "Apply");
        Assert.That(await ReceiptOptions(), Does.Contain("30.00 available"));
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = receiptNumber, ["Input.Amount"] = "30" });
        await AssertLearningHint(invoice, "This invoice is settled");
        Assert.That(await ReceiptOptions(), Does.Not.Contain("value=\"" + receiptNumber + "\""));
        await AssertLearningHint(sale, "Consider closing the order", "Close");
        await OrderAction(sale, "Close");
        await AssertLearningHint(sale, "Order processing is complete");
        if (guidedProcesses)
        {
            await AssertGuidedStep(purchase, "apply", DERP.Processes.StepCompletion.Completed, DERP.Processes.StepReadiness.NotApplicable);
            await AssertGuidedStep(sale, "apply", DERP.Processes.StepCompletion.Completed, DERP.Processes.StepReadiness.NotApplicable);
            await AssertGuidedStep(sale, "accounting", DERP.Processes.StepCompletion.NotStarted, DERP.Processes.StepReadiness.Available);
        }
        var salesHtml = await Get(sale);
        var purchaseHtml = await Get(purchase);
        if (!guidedProcesses)
        {
            foreach (var html in new[] { salesHtml, purchaseHtml })
                Assert.That(html, Does.Not.Contain("class=\"process-drawer\"").And.Not.Contain("class=\"workflow-hint\"")
                    .And.Not.Contain("data-widget-key=\"processes.").And.Not.Contain("href=\"/processes\""));
        }
        Assert.Multiple(() =>
        {
            Assert.That(salesHtml, Does.Contain("FullyInvoiced"));
            Assert.That(salesHtml, Does.Contain("Settled"));
            Assert.That(salesHtml, Does.Contain("Closed"));
            Assert.That(salesHtml, Does.Contain("Recorded evidence"));
            Assert.That(purchaseHtml, Does.Contain("FullyReceived"));
            Assert.That(purchaseHtml, Does.Contain("Settled"));
            Assert.That(purchaseHtml, Does.Contain("Receipt accrual journal"));
        });
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var processJournals = await db.JournalEntries.AsNoTracking().Where(j => j.SourceModule != null).Include(j => j.Postings).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(processJournals, Has.Count.EqualTo(5));
            Assert.That(processJournals.All(j => j.Status == JournalEntryStatus.Posted && j.PostedBy == FixtureAuthentication.ActorId), Is.True);
            Assert.That(processJournals.All(j => j.Postings.Sum(p => p.Debit - p.Credit) == 0), Is.True);
        });
        var journalId = processJournals[0].Id;
        var sourceJournal = await Get("/finance/journals/" + journalId);
        Assert.That(sourceJournal, Does.Not.Contain("Append posting"));
    }

    [Test]
    public async Task Shipping_without_stock_renders_the_domain_trace_without_mutating_documents()
    {
        await Master("customers", "BLOCK-C", "Blocked customer");
        await Master("items", "BLOCK-I", "Blocked item");
        await Master("warehouses", "BLOCK-L", "Blocked warehouse");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "BLOCK-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "BLOCK-I", ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        var (page, fields) = await WarehouseForm(sale, "Ship", new()
            { ["Input.WarehouseCode"] = "BLOCK-L", ["Input.Quantity"] = "1" });
        using var blocked = await Post(page, fields);
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("Shipment blocked").And.Contain("Decision details"));
        // A failed shipment leaves no downstream document that would prevent cancellation.
        await OrderAction(sale, "Cancel", new() { ["Input.Reason"] = "No stock available" });
        Assert.That(await Get(sale), Does.Contain("Cancelled"));
        await AssertLearningHint(sale, "This order is cancelled");
    }

    [Test]
    public async Task Missing_posting_mapping_is_form_feedback_and_does_not_post_a_payment()
    {
        await Master("vendors", "NO-MAP-V", "Missing mapping vendor");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = "NO-MAP-V", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Unposted",
        });
        await using var missing = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString, ["Purchasing:Accounts:Inventory"] = "",
        });
        using var otherClient = missing.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await otherClient.GetStringAsync(payment);
        using var response = await otherClient.PostAsync(payment, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken"),
            ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15",
        }));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Configure Purchasing:Accounts:Payables"));
        Assert.That(await Get(payment), Does.Contain("Draft"));
    }

    [Test]
    public async Task Planning_web_and_http_support_setup_previews_scheduling_replay_and_incomplete_inputs()
    {
        var vendorPath = await Master("vendors", "PLAN-V", "Planning vendor");
        var itemPath = await Master("items", "PLAN-I", "Planning item");
        var locationPath = await Master("warehouses", "PLAN-L", "Planning warehouse");
        Guid MasterId(string path) => Guid.Parse(Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var itemId = MasterId(itemPath);
        var vendorId = MasterId(vendorPath);
        var warehouseId = MasterId(locationPath);
        const string setup = "/procure-to-pay/supplier-items";
        var setupHtml = await Get(setup);
        Assert.That(Regex.Matches(setupHtml, "<select\\b[^>]*name=\"ItemNumber\"").Count, Is.EqualTo(1));
        Assert.That(setupHtml, Does.Contain("name=\"Input.VendorNumber\"").And.Contain("Planning item").And.Contain("Planning vendor"));
        using (var saved = await Post(setup, new()
        {
            ["Input.ItemNumber"] = "PLAN-I", ["Input.VendorNumber"] = "PLAN-V", ["Input.LeadTimeDays"] = "3",
            ["Input.UnitPrice"] = "10", ["Input.VendorItemNumber"] = "PLAN-SKU",
        })) await AssertRedirect(saved);
        Assert.That(await Get(setup + "?ItemNumber=PLAN-I"), Does.Contain("PLAN-V"));
        using (var invalid = await Post(setup, new()
        {
            ["Input.ItemNumber"] = "PLAN-I", ["Input.VendorNumber"] = "PLAN-V", ["Input.LeadTimeDays"] = "-1",
            ["Input.UnitPrice"] = "10", ["Input.VendorItemNumber"] = "PLAN-SKU",
        }))
        {
            var invalidHtml = await invalid.Content.ReadAsStringAsync();
            Assert.That(invalidHtml, Does.Contain("between 0 and 3650"));
            foreach (var field in new[] { "Input.ItemNumber", "Input.VendorNumber" })
            {
                var select = Regex.Match(invalidHtml, $"<select\\b[^>]*name=\"{field}\"[^>]*>.*?</select>", RegexOptions.Singleline).Value;
                Assert.That(select, Does.Contain("selected=\"selected\"").And.Contain(field == "Input.ItemNumber" ? "PLAN-I" : "PLAN-V"));
            }
        }

        var purchase = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PLAN-V", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = "PLAN-I", ["Input.Quantity"] = "4", ["Input.Price"] = "10" });
        await OrderAction(purchase, "Submit");
        await Master("customers", "PLAN-C", "Planning customer");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PLAN-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "PLAN-I", ["Input.Quantity"] = "8", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "PLAN-L" });
        var shortagePath = $"/api/ims/planning/shortages?itemId={itemId}&warehouseId={warehouseId}&planningDate=2026-01-15";
        using (var result = await client.GetFromJsonAsync<JsonDocument>(shortagePath))
            Assert.That(result!.RootElement.GetProperty("data").GetProperty("isComplete").GetBoolean(), Is.False);
        Assert.That(await Get("/planning/shortages?ItemNumber=PLAN-I&WarehouseCode=PLAN-L&PlanningDate=2026-01-15"),
            Does.Contain("UnscheduledSupply"));

        await using var db = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
        var orderId = Guid.Parse(purchase.Split('/').Last());
        var lineId = await db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == orderId).Select(l => l.Id).SingleAsync();
        var schedulePath = $"/api/pms/purchasing/orders/{orderId}/lines/{lineId}/schedule";
        var request = new { commandId = Guid.NewGuid(), warehouseId, expectedDate = "2026-01-15" };
        // Unsafe requests require both the cookie and header token, even in local dev/test mode.
        using (var noToken = await client.PostAsJsonAsync(schedulePath, request))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var preview = await client.PostAsJsonAsync(schedulePath + "/preview", request))
            {
                Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync());
                Assert.That(await db.LineSchedules.AnyAsync(l => l.Id == lineId), Is.False);
            }
            using (var browserPreview = await Post(purchase, new()
            {
                ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "PreviewSchedule",
                ["Input.LineNumber"] = "1", ["Input.WarehouseCode"] = "PLAN-L", ["Input.Date"] = "2026-01-15",
            }))
                Assert.That(await browserPreview.Content.ReadAsStringAsync(), Does.Contain("Advisory only; no schedule changed"));
            using (var blockedPreview = await client.PostAsJsonAsync(schedulePath + "/preview", new { warehouseId, expectedDate = "2026-01-14" }))
            {
                Assert.That(blockedPreview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                using var result = JsonDocument.Parse(await blockedPreview.Content.ReadAsStringAsync());
                Assert.That(result.RootElement.GetProperty("data").GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
            }
            using (var blocked = await client.PostAsJsonAsync(schedulePath, new { commandId = Guid.NewGuid(), warehouseId, expectedDate = "2026-01-14" }))
            {
                Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(blocked.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
                using var result = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
                Assert.That(result.RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
            }
            using (var missingOrder = await client.PostAsJsonAsync($"/api/pms/purchasing/orders/{Guid.NewGuid()}/lines/{lineId}/schedule/preview", request))
                Assert.That(missingOrder.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            for (var i = 0; i < 2; i++)
            {
                using var saved = await client.PostAsJsonAsync(schedulePath, request);
                Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            }
            Assert.That(await db.LineSchedules.CountAsync(l => l.Id == lineId), Is.EqualTo(1));
            Assert.That(await Get(purchase), Does.Contain("Expected date").And.Contain("2026-01-15"));
            using (var changed = await client.PostAsJsonAsync(schedulePath, new { request.commandId, warehouseId, expectedDate = "2026-01-16" }))
                Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using (var supplier = await client.PutAsJsonAsync($"/api/pms/purchasing/supplier-items/{vendorId}/{itemId}", new { leadTimeDays = 5, unitPrice = 10, vendorItemNumber = "PLAN-SKU", isPreferred = false,
                expectedVersion = await db.SupplierItems.AsNoTracking().Where(s => s.VendorId == vendorId && s.ItemId == itemId).Select(s => s.Version).SingleAsync() }))
                Assert.That(supplier.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using (var invalid = await client.PutAsJsonAsync($"/api/pms/purchasing/supplier-items/{vendorId}/{itemId}", new { leadTimeDays = -1 }))
                Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using (var missing = await client.PutAsJsonAsync($"/api/pms/purchasing/supplier-items/{vendorId}/{itemId}", new { }))
                Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await missing.Content.ReadAsStringAsync());
            using (var links = await client.GetFromJsonAsync<JsonDocument>($"/api/pms/purchasing/supplier-items?itemId={itemId}"))
                Assert.That(links!.RootElement.GetProperty("data")[0].GetProperty("leadTimeDays").GetInt32(), Is.EqualTo(5));
            using (var complete = await client.GetFromJsonAsync<JsonDocument>(shortagePath))
            {
                var data = complete!.RootElement.GetProperty("data");
                Assert.That(data.GetProperty("isComplete").GetBoolean(), Is.True);
                Assert.That(data.GetProperty("calculation").GetProperty("totalShortage").GetDecimal(), Is.EqualTo(4));
            }
            var planningHtml = await Get("/planning/shortages?ItemNumber=PLAN-I&WarehouseCode=PLAN-L&PlanningDate=2026-01-15");
            Assert.That(planningHtml, Does.Contain("EXPEDITE required"));
            Assert.That(planningHtml, Does.Contain("PurchaseOrderLine"));
            using (var missing = await client.GetAsync($"/api/ims/planning/shortages?itemId={Guid.NewGuid()}&warehouseId={warehouseId}&planningDate=2026-01-15"))
                Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using (var invalid = await client.GetAsync($"/api/pms/purchasing/supplier-items?itemId={itemId}&limit=0"))
                Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }

    private async Task<string> Master(string kind, string? number, string name) => await Create(kind == "warehouses" ? "/warehouse/warehouses/new" : $"/master-data/{kind}/new", new()
    {
        ["Input.Number"] = number ?? "", ["Input.Name"] = name, ["Input.IsActive"] = "true",
        ["Input.StockingUnit"] = "EA", ["Input.StandardPrice"] = "5",
    });

    private async Task Append(string path, string account, string debit, string credit)
    {
        var html = await Get(path);
        using var response = await Post(path + "?handler=Add", new()
        {
            ["version"] = Hidden(html, "version"), ["accountNumber"] = account, ["debit"] = debit, ["credit"] = credit,
        });
        await AssertRedirect(response);
    }

    private async Task<string> OrderAction(string path, string action, Dictionary<string, string>? extras = null, bool stayOnOrder = false)
    {
        var values = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = action, ["Input.Date"] = "2026-01-15",
            ["Input.DueDate"] = "2026-02-15", ["Input.LineNumber"] = "1", ["Input.WarehouseCode"] = "FLOW-L",
        };
        foreach (var pair in extras ?? []) values[pair.Key] = pair.Value;
        if (action is "Ship" or "Receive")
        {
            var (page, fields) = await WarehouseForm(path, action, values);
            using var executed = await Post(page, fields);
            return await AssertRedirect(executed);
        }
        using var response = await Post(path, values);
        var target = await AssertRedirect(response);
        // Existing accounting/warehouse scenarios explicitly finish review as part of setup.
        // Approval-specific tests POST Submit and review separately.
        if (action == "Submit")
        {
            var pending = await Get(path);
            var submission = Hidden(pending, "Input.SubmissionId", required: false);
            if (submission.Length > 0)
            {
                var document = path.Replace("/order-to-cash/", "/sales/", StringComparison.Ordinal)
                    .Replace("/procure-to-pay/", "/purchasing/", StringComparison.Ordinal);
                using var approved = await Post(document + "?process=true", new()
                {
                    ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Approve",
                    ["Input.ExpectedVersion"] = Hidden(pending, "Input.ExpectedVersion"),
                    ["Input.SubmissionId"] = submission
                });
                await AssertRedirect(approved);
            }
        }
        if (action != "PrepareInvoice") return target;
        Assert.That(target, Does.StartWith(path).And.Contain("finance=PostInvoice"));
        if (stayOnOrder) return target;
        // Legacy standalone-page coverage still opens the owning invoice explicitly.
        // The order-workspace tests exercise the returned inline continuation.
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("http://localhost" + target).Query);
        return path.Split("/orders/")[0] + "/invoices/" + query["invoiceId"];
    }

    private async Task InvoiceAction(string path, string action, Dictionary<string, string>? extras = null)
    {
        var values = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = action, ["Input.Date"] = "2026-01-15",
        };
        foreach (var pair in extras ?? []) values[pair.Key] = pair.Value;
        using var response = await Post(path, values);
        await AssertRedirect(response);
    }

    // Legacy workflow fixtures now execute the real warehouse workspace, including explicit scheduling.
    private async Task<(string Page, Dictionary<string, string> Fields)> WarehouseForm(
        string path, string action, Dictionary<string, string> values)
    {
        var id = Guid.Parse(path.Split('/').Last().Split('?')[0]);
        var lineNumber = int.Parse(values.GetValueOrDefault("Input.LineNumber", "1"), System.Globalization.CultureInfo.InvariantCulture);
        var warehouseCode = values.GetValueOrDefault("Input.WarehouseCode", "FLOW-L").Trim().ToUpperInvariant();
        Guid lineId;
        bool scheduled;
        if (action == "Receive")
        {
            await using var db = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
            lineId = await db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == id && l.LineNumber == lineNumber).Select(l => l.Id).SingleAsync();
            scheduled = await db.LineSchedules.AnyAsync(s => s.Id == lineId);
        }
        else
        {
            await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
            lineId = await db.SalesOrderLines.Where(l => l.SalesOrderId == id && l.LineNumber == lineNumber).Select(l => l.Id).SingleAsync();
            scheduled = await db.LineSchedules.AnyAsync(s => s.Id == lineId);
        }
        if (!scheduled) await OrderAction(path, "Schedule", new()
        {
            ["Input.LineNumber"] = lineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Input.WarehouseCode"] = warehouseCode, ["Input.Date"] = "2026-01-15"
        });
        await using var warehouses = new DERP.Warehouse.WarehouseDbContext(ModuleContexts.Options<DERP.Warehouse.WarehouseDbContext>("warehouses", connectionString));
        var binId = await warehouses.Warehouses.Where(w => w.Code == warehouseCode).Select(w => w.DefaultBinId).SingleAsync();
        return ($"/warehouse/{(action == "Receive" ? "purchase-orders" : "orders")}/{id}", new()
        {
            ["Input.CommandId"] = values.GetValueOrDefault("Input.CommandId", Guid.NewGuid().ToString()),
            ["Input.Action"] = "AllocateAndShip",
            ["Input.Date"] = values.GetValueOrDefault("Input.Date", "2026-01-15"),
            ["Input.CarrierId"] = values.GetValueOrDefault("Input.FreightProvider", ""),
            ["Input.Selections[0].LineId"] = lineId.ToString(),
            ["Input.Selections[0].BinId"] = binId.ToString(),
            ["Input.Selections[0].Quantity"] = values.GetValueOrDefault("Input.Quantity", "0")
        });
    }

    private async Task PostFund(string path)
    {
        await AssertFundOperationForm(path);
        using var response = await Post(path, new() { ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15" });
        await AssertRedirect(response);
    }

    private async Task<string> FundNumber(string path)
    {
        var html = await Get(path);
        return Regex.Match(html, @"<h1>(?:Customer receipt|Vendor payment) ([^<]+)</h1>").Groups[1].Value;
    }

    private async Task Supplier(string vendor, string item, string price)
    {
        using var saved = await Post("/procure-to-pay/supplier-items", new()
        {
            ["Input.ItemNumber"] = item, ["Input.VendorNumber"] = vendor, ["Input.UnitPrice"] = price,
            ["Input.VendorItemNumber"] = "DEMO-" + item, ["Input.LeadTimeDays"] = "0",
        });
        await AssertRedirect(saved);
    }

    private async Task<string> Create(string path, Dictionary<string, string> values)
    {
        using var response = await PostNew(path, values);
        return await AssertRedirect(response);
    }

    private async Task<HttpResponseMessage> PostNew(string path, Dictionary<string, string> values)
    {
        var html = await Get(path);
        foreach (var name in new[] { "Input.Id", "Input.CommandId", "Input.NewId" })
        {
            var value = Hidden(html, name, required: false);
            if (value.Length > 0) values[name] = value;
        }
        return await Post(path, values);
    }

    private async Task<HttpResponseMessage> Post(string path, Dictionary<string, string> values)
    {
        var html = await Get(path.Split('?')[0]);
        var token = Hidden(html, "__RequestVerificationToken", required: false);
        if (token.Length == 0) token = Hidden(await Get("/finance/journals/new"), "__RequestVerificationToken");
        values["__RequestVerificationToken"] = token;
        return await client.PostAsync(path, new FormUrlEncodedContent(values));
    }

    private async Task<string> Get(string path)
    {
        using var response = await client.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path + "\n" + html);
        return html;
    }

    private static async Task<string> AssertRedirect(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        return response.Headers.Location!.ToString();
    }

    private static string Hidden(string html, string name, bool required = true)
    {
        var pattern = "<input(?=[^>]*name=\"" + Regex.Escape(name) + "\")(?=[^>]*value=\"([^\"]*)\")[^>]*>";
        var match = Regex.Match(html, pattern);
        if (required) Assert.That(match.Success, Is.True, "Missing form input: " + name);
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}
