using System.Net;
using Microsoft.EntityFrameworkCore;
using DERP.Migrations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Order_workspace_delivery_and_tax_stay_inline_and_invalidate_after_line_changes()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var partner = "DELIVERY-" + suffix;
        var customerPath = await Master("customers", partner, "Inline delivery customer");
        await Master("items", partner, "Inline delivery item");
        var customerId = Guid.Parse(System.Text.RegularExpressions.Regex.Match(customerPath, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var addressPage = $"/master-data/customers/{customerId}/addresses";
        var shipId = Hidden(await Get(addressPage), "Input.Id");
        using (var saved = await Post(addressPage, new()
        {
            ["Input.Id"] = shipId, ["Input.ShipTo"] = "true", ["Input.IsActive"] = "true", ["Input.Code"] = "MAIN", ["Input.Name"] = "Receiver",
            ["Input.Line1"] = "1 Main St", ["Input.City"] = "Austin", ["Input.Region"] = "TX", ["Input.PostalCode"] = "78701", ["Input.CountryCode"] = "US"
        })) await AssertRedirect(saved);
        var originId = await DemoFreightOrigin("DELIVERY-ORIGIN-" + suffix);
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = partner, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = partner, ["Input.Quantity"] = "1" });
        var html = await Get(path);
        Assert.That(html, Does.Contain("Save delivery and freight").And.Not.Contain("id=\"tax-action-title\""));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "id=\"order-delivery\"").Count, Is.EqualTo(1));
        Assert.That(html.IndexOf("id=\"delivery-action-title\"", StringComparison.Ordinal), Is.GreaterThan(html.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal)));
        using (var saved = await Post(path + "?handler=Delivery", new()
        {
            ["Delivery.DeliveryCommandId"] = Hidden(html, "Delivery.DeliveryCommandId"),
            ["Delivery.ShipToId"] = shipId, ["Delivery.CarrierId"] = "demo-postal", ["Delivery.ServiceId"] = "first-class",
            ["Delivery.OriginWarehouseId"] = originId, ["Delivery.PlannedShipDate"] = "2026-01-15"
        })) Assert.That(await AssertRedirect(saved), Does.StartWith(path).And.EndWith("#order-delivery"));
        html = await Get(path);
        Assert.That(html, Does.Contain("Delivery and freight saved."));
        AssertChargeDisclosure(html, "Change delivery and freight", false);
        Assert.That(html, Does.Contain("id=\"tax-action-title\""));
        using (var calculated = await Post(path + "?handler=Calculate", new() { ["Delivery.TaxCommandId"] = Hidden(html, "Delivery.TaxCommandId") })) await AssertRedirect(calculated);
        html = await Get(path);
        Assert.That(html, Does.Contain("Tax calculated for this order."));
        AssertChargeDisclosure(html, "Change delivery and freight", false);
        AssertChargeDisclosure(html, "Recalculate tax", false);
        AssertChargeDisclosure(html, "View tax breakdown", false);
        Assert.That(html, Does.Contain("Jurisdiction").And.Contain("Taxable amount").And.Contain("SIMULATED-NO-RATES"));
        await using (var failingFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Singleton<DERP.Tax.ITaxProvider>(new UnavailableDeliveryTax())))))
        {
            var previous = client;
            using var failingClient = failingFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            client = failingClient;
            try
            {
                var taxCommand = Hidden(html, "Delivery.TaxCommandId");
                using var failed = await Post(path + "?handler=Calculate", new() { ["Delivery.TaxCommandId"] = taxCommand });
                var retry = await failed.Content.ReadAsStringAsync();
                AssertChargeDisclosure(retry, "Recalculate tax", true);
                AssertChargeDisclosure(retry, "Change delivery and freight", false);
                Assert.That(retry, Does.Contain("Tax provider failed; no new calculation was applied."));
                Assert.That(Hidden(retry, "Delivery.TaxCommandId"), Is.EqualTo(taxCommand));
                Assert.That(retry, Does.Contain("View tax breakdown"));
            }
            finally { client = previous; }
        }
        var deliveryCommand = Hidden(html, "Delivery.DeliveryCommandId");
        using (var malformed = await Post(path + "?handler=Delivery", new()
        {
            ["Delivery.DeliveryCommandId"] = deliveryCommand, ["Delivery.ShipToId"] = shipId,
            ["Delivery.CarrierId"] = "demo-express", ["Delivery.ServiceId"] = "first-class",
            ["Delivery.OriginWarehouseId"] = originId, ["Delivery.PlannedShipDate"] = "2026-01-15"
        }))
        {
            var retry = await malformed.Content.ReadAsStringAsync();
            AssertChargeDisclosure(retry, "Change delivery and freight", true);
            Assert.That(Hidden(retry, "Delivery.DeliveryCommandId"), Is.EqualTo(deliveryCommand));
            Assert.That(retry, Does.Contain("Choose an active carrier and one of its active service levels"));
            Assert.That(retry.IndexOf("role=\"alert\"", StringComparison.Ordinal), Is.GreaterThan(retry.IndexOf("<caption>Agreed order lines", StringComparison.Ordinal)));
        }
        using (var unrelated = await Post(path, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "AddLine", ["Input.ItemNumber"] = partner,
            ["Input.Quantity"] = "bad-quantity"
        }))
        {
            var retry = await unrelated.Content.ReadAsStringAsync();
            Assert.That(retry, Does.Not.Contain("name=\"Delivery.ShippingAmount\"").And.Contain("value=\"first-class\""));
            Assert.That(retry, Does.Contain("value=\"" + shipId + "\" selected=\"selected\""));
        }
        using (var saved = await Post(path + "?handler=Delivery", new()
        {
            ["Delivery.DeliveryCommandId"] = Guid.NewGuid().ToString(), ["Delivery.ShipToId"] = shipId,
            ["Delivery.CarrierId"] = "demo-postal", ["Delivery.ServiceId"] = "first-class",
            ["Delivery.OriginWarehouseId"] = originId, ["Delivery.PlannedShipDate"] = "2026-01-15"
        })) await AssertRedirect(saved);
        html = await Get(path);
        AssertChargeDisclosure(html, "Change delivery and freight", false);
        Assert.That(html, Does.Not.Contain("<summary>Recalculate tax</summary>"));
        using (var calculated = await Post(path + "?handler=Calculate", new() { ["Delivery.TaxCommandId"] = Hidden(html, "Delivery.TaxCommandId") })) await AssertRedirect(calculated);
        AssertChargeDisclosure(await Get(path), "Recalculate tax", false);
        await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        var id = Guid.Parse(path.Split('/').Last());
        Assert.That((await db.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).CurrentTaxCalculationId, Is.Not.Null);
        await OrderAction(path, "ChangeLine", new() { ["Input.Quantity"] = "2", ["Input.Price"] = "5" });
        Assert.That((await db.SalesOrders.AsNoTracking().SingleAsync(o => o.Id == id)).CurrentTaxCalculationId, Is.Null);
        html = await Get(path);
        AssertChargeDisclosure(html, "Change delivery and freight", false);
        Assert.That(html, Does.Contain("id=\"tax-action-title\"").And.Not.Contain("<summary>Recalculate tax</summary>"));
        using (var calculated = await Post(path + "?handler=Calculate", new() { ["Delivery.TaxCommandId"] = Hidden(html, "Delivery.TaxCommandId") })) await AssertRedirect(calculated);
        await OrderAction(path, "Submit");
        html = await Get(path);
        Assert.That(html, Does.Not.Contain("id=\"delivery-action-title\"").And.Not.Contain("id=\"tax-action-title\""));
        AssertChargeDisclosure(html, "View tax breakdown", false);
    }

    private sealed class UnavailableDeliveryTax : DERP.Tax.ITaxProvider
    {
        public Task<DERP.Tax.TaxResult> Calculate(DERP.Tax.TaxRequest request, CancellationToken ct = default) =>
            throw new DERP.Tax.TaxProviderException("Unavailable", new HttpRequestException("Offline"));
    }

    private static void AssertFinanceHeading(string html, string expected)
    {
        var title = System.Text.RegularExpressions.Regex.Match(html, "<h2 id=\"order-finance-title\"[^>]*>([^<]+)</h2>").Groups[1].Value;
        Assert.That(WebUtility.HtmlDecode(title), Is.EqualTo(expected));
        Assert.That(html, Does.Not.Contain(">Order accounting</h2>").And.Not.Contain(">Next order action</h2>"));
    }

    private static void AssertChargeDisclosure(string html, string summary, bool open)
    {
        var match = System.Text.RegularExpressions.Regex.Match(html,
            "<details(?<attributes>[^>]*)>\\s*<summary>" + System.Text.RegularExpressions.Regex.Escape(summary) + "</summary>");
        Assert.That(match.Success, Is.True, summary);
        Assert.That(match.Groups["attributes"].Value.Contains("open", StringComparison.Ordinal), Is.EqualTo(open), summary);
    }

    [Test]
    public async Task Order_workspace_can_cancel_a_draft_invoice_without_an_unrelated_date()
    {
        var number = "CANCEL-" + Guid.NewGuid().ToString("N")[..8];
        await Master("customers", number, "Inline cancellation customer");
        await Master("items", number, "Inline cancellation item");
        var path = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = number, ["Input.Quantity"] = "1" });
        await OrderAction(path, "Submit");
        var prepared = await OrderAction(path, "PrepareInvoice", stayOnOrder: true);
        var invoiceId = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("http://localhost" + prepared).Query)["invoiceId"].ToString();
        var html = await Get(path + "?finance=CancelInvoice&invoiceId=" + invoiceId);
        var form = System.Text.RegularExpressions.Regex.Match(html, "<form[^>]*action=\"[^\"]*handler=Finance[^\"]*\"[\\s\\S]*?</form>").Value;
        AssertFinanceHeading(html, "Cancel the draft customer invoice");
        Assert.That(form, Does.Contain("name=\"Finance.Reason\"").And.Not.Contain("name=\"Finance.Date\""));
        using var cancelled = await Post(path + "?handler=Finance", new()
        {
            ["Finance.CommandId"] = Hidden(form, "Finance.CommandId"), ["Finance.DocumentId"] = Hidden(form, "Finance.DocumentId"),
            ["Finance.InvoiceId"] = invoiceId, ["Finance.Action"] = "CancelInvoice", ["Finance.Reason"] = "Replace draft"
        });
        await AssertRedirect(cancelled);
        Assert.That(await Get(path), Does.Contain("Cancelled"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Order_workspace_retains_validation_ids_lists_multiple_drafts_and_rejects_foreign_targets(bool purchasing)
    {
        var suffix = "SAFE-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", suffix, "Safe workspace partner");
        await Master("items", suffix, "Safe workspace item");
        if (purchasing) await Supplier(suffix, suffix, "5");
        var root = purchasing ? "/procure-to-pay" : "/order-to-cash";
        var path = await Create(root + "/orders/new", new() { ["Input.PartnerNumber"] = suffix, ["Input.Date"] = "2026-01-15" });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = suffix, ["Input.Quantity"] = "2", ["Input.Price"] = "5" });
        await OrderAction(path, "Submit");
        var operation = purchasing ? "Receive" : "Ship";
        var postPath = path + "?operation=" + operation + "&handler=Finance";
        var html = await Get(path + "?operation=" + operation);
        var commandId = Hidden(html, "Finance.CommandId");
        var documentId = Hidden(html, "Finance.DocumentId");
        using (var invalid = await Post(postPath, new()
        {
            ["Finance.CommandId"] = commandId, ["Finance.DocumentId"] = documentId, ["Finance.Action"] = "RecordCash",
            ["Finance.Date"] = "2026-01-15", ["Finance.Amount"] = "bad-amount", ["Finance.Reference"] = "Retained reference"
        }))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var retry = await invalid.Content.ReadAsStringAsync();
            Assert.That(Hidden(retry, "Finance.Amount"), Is.EqualTo("bad-amount"));
            Assert.That(Hidden(retry, "Finance.CommandId"), Is.EqualTo(commandId));
            Assert.That(Hidden(retry, "Finance.DocumentId"), Is.EqualTo(documentId));
            if (purchasing)
                Assert.That(retry, Does.Contain("/warehouse/purchase-orders/" + path.Split('/').Last()));
            else
                Assert.That(retry, Does.Contain("Resolve the funding or credit hold").And.Not.Contain("name=\"Input.WarehouseCode\""));
        }
        var secondId = Guid.NewGuid().ToString();
        foreach (var (id, amount) in new[] { (documentId, "4"), (secondId, "6") })
        {
            using var recorded = await Post(postPath, new()
            {
                ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = id, ["Finance.Action"] = "RecordCash",
                ["Finance.Date"] = "2026-01-15", ["Finance.Amount"] = amount, ["Finance.Reference"] = "Linked draft"
            });
            await AssertRedirect(recorded);
        }
        html = await Get(path + "?operation=" + operation);
        Assert.That(html, Does.Contain("value=\"" + documentId + "\"").And.Contain("value=\"" + secondId + "\""));
        var foreignOrder = await Create(root + "/orders/new", new() { ["Input.PartnerNumber"] = suffix, ["Input.Date"] = "2026-01-15" });
        using (var forged = await Post(foreignOrder + "?handler=Finance", new()
        {
            ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
            ["Finance.Action"] = "PostCash", ["Finance.CashId"] = documentId, ["Finance.Date"] = "2026-01-15"
        }))
            Assert.That(await forged.Content.ReadAsStringAsync(), Does.Contain("Select a cash document started from this order."));
        foreach (var action in new[] { "PostCash", "AssignCash" })
        {
            using var saved = await Post(postPath, new()
            {
                ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
                ["Finance.Action"] = action, ["Finance.CashId"] = documentId, ["Finance.Date"] = "2026-01-15", ["Finance.Method"] = "Bank transfer"
            });
            await AssertRedirect(saved);
        }
        Assert.That(await Get(path + "?operation=" + operation), Does.Contain("6.00 still needed"));
        using var forgedInvoice = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
            ["Finance.Action"] = "PostInvoice", ["Finance.InvoiceId"] = Guid.NewGuid().ToString(), ["Finance.Date"] = "2026-01-15"
        });
        Assert.That(await forgedInvoice.Content.ReadAsStringAsync(), Does.Contain("Select an invoice belonging to this order."));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Order_workspace_funds_prepay_inline_and_resumes_fulfillment(bool purchasing)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var partner = "INLINE-P-" + suffix;
        var item = "INLINE-I-" + suffix;
        await Master(purchasing ? "vendors" : "customers", partner, "Inline partner");
        await Master("items", item, "Inline item");
        if (purchasing) await Supplier(partner, item, "5");
        var path = await Create($"/{(purchasing ? "procure-to-pay" : "order-to-cash")}/orders/new", new()
        {
            ["Input.PartnerNumber"] = partner, ["Input.Date"] = "2026-01-15"
        });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "5" });
        await OrderAction(path, "Submit");
        var operation = purchasing ? "Receive" : "Ship";
        var selected = path + "?operation=" + operation;
        var html = await Get(selected);
        AssertFinanceHeading(html, purchasing ? "Record a vendor payment" : "Record a customer receipt");
        Assert.That(html, Does.Contain("10.00 still needed"));
        AccountingStageTests.AssertStage(html, 1);
        if (!purchasing)
        {
            Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "id=\"order-workspace\"").Count, Is.EqualTo(1));
            Assert.That(html.IndexOf("id=\"order-workspace\"", StringComparison.Ordinal), Is.GreaterThan(html.IndexOf("id=\"payment-terms-title\"", StringComparison.Ordinal)));
            Assert.That(html, Does.Not.Contain("id=\"logistics-title\"").And.Not.Contain("name=\"Input.WarehouseCode\""));
            Assert.That(html, Does.Contain("class=\"payment-state\"").And.Contain("Prepayment required"));
            Assert.That(html, Does.Not.Contain("id=\"fulfillment-handoff-title\""));
            AssertChargeDisclosure(html, "Terms, credit and payment definitions", false);
            Assert.That(html, Does.Contain("/order-to-cash/learn/customer-payments#customer-receipt").And.Contain("/order-to-cash/learn/customer-payments#payment-steps"));
        }
        Assert.That(html.IndexOf("order-finance-title", StringComparison.Ordinal), Is.LessThan(html.IndexOf("<h2 id=\"order-operation-title", StringComparison.Ordinal)));
        var cashId = Hidden(html, "Finance.DocumentId");
        var values = new Dictionary<string, string>
        {
            ["Finance.CommandId"] = Hidden(html, "Finance.CommandId"), ["Finance.DocumentId"] = cashId,
            ["Finance.Action"] = "RecordCash", ["Finance.Date"] = "2026-01-15", ["Finance.Amount"] = "10", ["Finance.Reference"] = "Inline funding"
        };
        var postPath = selected + "&handler=Finance";
        using (var recorded = await Post(postPath, values))
        {
            var target = await AssertRedirect(recorded);
            Assert.That(target, Does.StartWith(path).And.Contain("operation=" + operation).And.Contain("finance=PostCash"));
        }
        using (var replay = await Post(postPath, values)) await AssertRedirect(replay);
        html = await Get(selected); // No query/session continuation is needed to find the linked draft.
        Assert.That(Hidden(html, "Finance.Action"), Is.EqualTo("PostCash"));
        AccountingStageTests.AssertStage(html, 2);
        Assert.That(html, Does.Contain("saved, not posted to accounting"));
        var cashPage = purchasing ? "/procure-to-pay/payments/" : "/order-to-cash/receipts/";
        AccountingStageTests.AssertStage(await Get(cashPage + cashId), 2);
        await AssertDraftHasNoJournal(purchasing, false, Guid.Parse(cashId));
        AssertFinanceHeading(html, purchasing ? "Review and post the vendor payment" : "Review and post the customer receipt");
        using (var posted = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Hidden(html, "Finance.CommandId"), ["Finance.DocumentId"] = Hidden(html, "Finance.DocumentId"),
            ["Finance.Action"] = "PostCash", ["Finance.CashId"] = cashId, ["Finance.Date"] = "2026-01-15"
        })) await AssertRedirect(posted);
        html = await Get(selected);
        Assert.That(Hidden(html, "Finance.Action"), Is.EqualTo("AssignCash"));
        Assert.That(html, Does.Not.Contain("class=\"accounting-stage\""));
        Assert.That(await Get(cashPage + cashId), Does.Not.Contain("class=\"accounting-stage\""));
        AssertFinanceHeading(html, purchasing ? "Assign a posted vendor payment to this order" : "Assign a posted customer receipt to this order");
        Assert.That(html, Does.Contain("How was this payment made? (required)")
            .And.Contain("required aria-describedby=\"order-payment-method-help\"")
            .And.Contain("e.g. Bank transfer, card, or check")
            .And.Contain(purchasing ? "paid to the vendor" : "received from the customer")
            .And.Contain("saved with the order funding assignment; it does not initiate a payment or charge a card.")
            .And.Not.Contain("Payment method label"));
        using (var failed = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Hidden(html, "Finance.CommandId"), ["Finance.DocumentId"] = Hidden(html, "Finance.DocumentId"),
            ["Finance.Action"] = "AssignCash", ["Finance.CashId"] = cashId
        })) Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var assigned = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Hidden(html, "Finance.CommandId"), ["Finance.DocumentId"] = Hidden(html, "Finance.DocumentId"),
            ["Finance.Action"] = "AssignCash", ["Finance.CashId"] = cashId, ["Finance.Method"] = "Bank transfer"
        })) await AssertRedirect(assigned);
        html = await Get(selected);
        Assert.That(html, Does.Not.Contain("id=\"order-finance-title\""));
        if (!purchasing)
        {
            Assert.That(html, Does.Contain("Fully funded").And.Contain("No additional payment needed for funding.").And.Contain("Funding does not mean an invoice has been settled."));
            Assert.That(html, Does.Contain("Now put on your Warehouse hat").And.Contain("the goods still need to ship.")
                .And.Contain("/order-to-cash/learn/customer-payments#fulfillment-handoff"));
            var handoff = System.Text.RegularExpressions.Regex.Match(html,
                """<section id="fulfillment-handoff"[\s\S]*?</section>""").Value;
            Assert.That(handoff, Does.Contain("decision-action department-action role-handoff")
                .And.Contain("Role handoff").And.Not.Contain("Decision-graph action")
                .And.Contain("href=\"#order-operation-title\""));
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(html,
                """</section>\s*<section id="fulfillment-handoff"[\s\S]*?</section>\s*<section[^>]*aria-labelledby="order-operation-title">"""), Is.True,
                "The handoff belongs outside Payment and terms, immediately before its action.");
            var planning = await Get(path + "?operation=Schedule");
            Assert.That(planning, Does.Contain("Now put on your Planning hat").And.Contain("Plan where and when to ship"));
            Assert.That(await Get(path + "?operation=PrepareInvoice"), Does.Not.Contain("id=\"fulfillment-handoff-title\""));
            AssertChargeDisclosure(html, "Terms, credit and payment definitions", false);
            Assert.That(html, Does.Contain("<th scope=\"col\">Receipt</th>").And.Contain("<th scope=\"col\" class=\"number\">Unapplied</th>"));
            AssertChargeDisclosure(html, "Other payment actions", false);
            Assert.That(html.IndexOf("id=\"order-cash-records-title\"", StringComparison.Ordinal), Is.LessThan(html.IndexOf("id=\"logistics-title\"", StringComparison.Ordinal)));
            Assert.That(html, Does.Contain("Customer receipts for this order").And.Contain("/order-to-cash/learn/customer-payments#customer-receipt"));
        }
        Assert.That(html, Does.Contain("/warehouse/" + (purchasing ? "purchase-orders/" : "orders/") + path.Split('/').Last()));
        if (purchasing)
        {
            Assert.That(WebUtility.HtmlDecode(html), Does.Contain("Now put on your Warehouse hat").And.Contain("Planning → Warehouse"));
            Assert.That(WebUtility.HtmlDecode(await Get(path + "?operation=Schedule")),
                Does.Contain("Now put on your Planning hat").And.Contain("Purchasing and payment → Planning"));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "id=\"order-workspace\"").Count, Is.EqualTo(1));
            var warehouse = "INLINE-L-" + suffix;
            await Master("warehouses", warehouse, "Inline receiving");
            var receivedTarget = await OrderAction(path, "Receive", new() { ["Input.WarehouseCode"] = warehouse, ["Input.Quantity"] = "2" });
            Assert.That(receivedTarget, Does.StartWith("/warehouse/purchase-orders/"));
            Assert.That(await Get(path), Does.Contain("Now put on your Accounts payable hat").And.Contain("Warehouse → Accounts payable"));
            var invoiceAction = await Get(path + "?operation=PrepareInvoice");
            var title = System.Text.RegularExpressions.Regex.Match(invoiceAction, "<h2 id=\"order-operation-title\"[^>]*>([^<]+)</h2>").Groups[1].Value;
            Assert.That(WebUtility.HtmlDecode(title), Is.EqualTo("Receive the vendor’s invoice"));
            var workspaceStart = invoiceAction.IndexOf("id=\"order-workspace\"", StringComparison.Ordinal);
            Assert.That(invoiceAction.IndexOf("id=\"physical-receipts\"", StringComparison.Ordinal), Is.InRange(0, workspaceStart - 1));
            Assert.That(invoiceAction.IndexOf("id=\"order-cash-records-title\"", StringComparison.Ordinal), Is.InRange(0, workspaceStart - 1));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(invoiceAction, "id=\"physical-receipts\"").Count, Is.EqualTo(1));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(invoiceAction, "id=\"order-cash-records-title\"").Count, Is.EqualTo(1));
            Assert.That(invoiceAction, Does.Contain("<caption class=\"sr-only\">Inventory received for this order</caption>")
                .And.Contain("<caption class=\"sr-only\">Vendor payment balances and order links</caption>")
                .And.Contain("<th scope=\"col\">Stock movement</th>")
                .And.Contain("<th scope=\"col\">Payment</th>"));
        }
        AccountingStageTests.AssertStage(await Get(path + "?operation=PrepareInvoice"), 1);
        var prepared = await OrderAction(path, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "INLINE-" + suffix }, stayOnOrder: true);
        Assert.That(prepared, Does.StartWith(path).And.Contain("finance=PostInvoice"));
        html = await Get(prepared);
        var invoiceId = Hidden(html, "Finance.InvoiceId");
        if (!purchasing)
        {
            var logisticsStart = html.IndexOf("id=\"logistics-title\"", StringComparison.Ordinal);
            var billingStart = html.IndexOf("id=\"billing-handoff\"", StringComparison.Ordinal);
            Assert.That(billingStart, Is.GreaterThan(logisticsStart));
            Assert.That(html.IndexOf("id=\"order-workspace\"", StringComparison.Ordinal), Is.GreaterThan(billingStart));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "id=\"order-workspace\"").Count, Is.EqualTo(1));
        }
        AccountingStageTests.AssertStage(html, 2);
        Assert.That(html, Does.Contain("saved, not posted to accounting"));
        var invoicePage = purchasing ? "/procure-to-pay/invoices/" : "/order-to-cash/invoices/";
        AccountingStageTests.AssertStage(await Get(invoicePage + invoiceId), 2);
        await AssertDraftHasNoJournal(purchasing, true, Guid.Parse(invoiceId));
        Assert.That(await Get(invoicePage + invoiceId + "?operation=Cancel"), Does.Not.Contain("class=\"accounting-stage\""));
        AssertFinanceHeading(html, purchasing ? "Review and post the vendor invoice" : "Review and post the customer invoice");
        Assert.That(html, Does.Contain("data-action-kind=\"" + (purchasing ? "PostVendorInvoice" : "PostCustomerInvoice") + "\""));
        AssertChargeDisclosure(html, "Other documents and actions", false);
        var primaryStart = html.IndexOf("<div class=\"action-panel__body\">", StringComparison.Ordinal);
        var secondaryStart = html.IndexOf("<details", primaryStart, StringComparison.Ordinal);
        var primary = html[primaryStart..secondaryStart];
        Assert.That(primary, Does.Contain("aria-label=\"Invoice review\"").And.Contain("action-panel__footer")
            .And.Not.Contain("Record a new").And.Not.Contain("unapplied").And.Not.Contain("Review and post</a>"));
        using (var postedInvoice = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
            ["Finance.Action"] = "PostInvoice", ["Finance.InvoiceId"] = invoiceId, ["Finance.Date"] = "2026-01-15"
        })) await AssertRedirect(postedInvoice);
        if (purchasing) await OrderAction(path, "Close"); // Settlement must remain available after order completion.
        html = await Get(selected);
        Assert.That(html, Does.Contain("Apply posted cash"));
        if (!purchasing)
        {
            var payments = html.IndexOf("class=\"order-payments\"", StringComparison.Ordinal);
            var cashRecords = html.IndexOf("id=\"order-cash-records-title\"", payments, StringComparison.Ordinal);
            var invoices = html.IndexOf("id=\"related-invoices\"", StringComparison.Ordinal);
            var billing = html.IndexOf("id=\"billing-handoff\"", StringComparison.Ordinal);
            var logistics = html.IndexOf("id=\"logistics-title\"", StringComparison.Ordinal);
            Assert.That(cashRecords, Is.GreaterThan(payments));
            Assert.That(billing, Is.GreaterThan(logistics));
            Assert.That(invoices, Is.GreaterThan(billing),
                "Invoice records and settlement follow the Warehouse → Accounts receivable handoff.");
            Assert.That(html.IndexOf("id=\"order-workspace\"", StringComparison.Ordinal), Is.GreaterThan(invoices));
            Assert.That(System.Text.RegularExpressions.Regex.Matches(html, "id=\"related-invoices\"").Count, Is.EqualTo(1));
        }
        if (purchasing)
        {
            foreach (var query in new[] { "", "?operation=Submit", "?operation=Close" })
            {
                var closed = await Get(path + query);
                Assert.That(closed, Does.Contain("Purchasing is complete for this order")
                    .And.Not.Contain("Submit purchase order")
                    .And.Not.Contain("Other available actions")
                    .And.Not.Contain("name=\"Input.Action\""));
                Assert.That(closed, Does.Contain("name=\"Finance.Action\""),
                    "Closing purchasing must not hide outstanding invoice settlement.");
            }
        }
        Assert.That(await Get(invoicePage + invoiceId), Does.Not.Contain("class=\"accounting-stage\""));
        AssertFinanceHeading(html, purchasing ? "Apply a vendor payment to the invoice" : "Apply a customer receipt to the invoice");
        using (var applied = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
            ["Finance.Action"] = "ApplyCash", ["Finance.InvoiceId"] = invoiceId, ["Finance.CashId"] = cashId,
            ["Finance.Date"] = "2026-01-15", ["Finance.Amount"] = "5"
        })) await AssertRedirect(applied);
        html = await Get(selected);
        Assert.That(html, Does.Contain("remaining 5.00"));
        using (var applied = await Post(postPath, new()
        {
            ["Finance.CommandId"] = Guid.NewGuid().ToString(), ["Finance.DocumentId"] = Guid.NewGuid().ToString(),
            ["Finance.Action"] = "ApplyCash", ["Finance.InvoiceId"] = invoiceId, ["Finance.CashId"] = cashId,
            ["Finance.Date"] = "2026-01-15", ["Finance.Amount"] = "5"
        })) await AssertRedirect(applied);
        html = await Get(selected);
        Assert.That(html, Does.Not.Contain("id=\"order-finance-title\""));
        var contexts = ModuleContexts.CreateAll(connectionString);
        try
        {
            var id = Guid.Parse(path.Split('/').Last());
            if (purchasing)
                Assert.That(await contexts.OfType<DERP.Payables.PayablesDbContext>().Single().Payments.CountAsync(c => c.SourceOrderId == id), Is.EqualTo(1));
            else
                Assert.That(await contexts.OfType<DERP.Receivables.ReceivablesDbContext>().Single().Receipts.CountAsync(c => c.SourceOrderId == id), Is.EqualTo(1));
        }
        finally { foreach (var context in contexts) await context.DisposeAsync(); }
    }
}
