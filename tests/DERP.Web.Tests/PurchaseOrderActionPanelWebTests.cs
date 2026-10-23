using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Accepted_unfunded_purchase_defaults_to_scheduling_not_resubmission_or_cancellation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var vendor = "AVAIL-V-" + suffix;
        var item = "AVAIL-I-" + suffix;
        await Master("vendors", vendor, "Availability vendor");
        await Master("items", item, "Availability item");
        await Supplier(vendor, item, "10");
        var path = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = vendor, ["Input.Date"] = "2026-01-15"
        });
        await OrderAction(path, "AddLine", new() { ["Input.ItemNumber"] = item, ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await OrderAction(path, "Submit");
        var html = await Get(path);
        var form = OperationFormHtml(html, "order-operation-title");
        Assert.Multiple(() =>
        {
            Assert.That(Hidden(form, "Input.Action"), Is.EqualTo("Schedule"));
            Assert.That(Regex.Match(html, "<h2 id=\"order-operation-title\"[^>]*>([^<]+)</h2>").Groups[1].Value, Is.EqualTo("Schedule line"));
            Assert.That(html, Does.Not.Contain(">Next order action</h2>"));
            foreach (var action in new[] { "Submit", "ChangeLine", "Revise", "Receive", "PrepareInvoice", "AssignPayment" })
                Assert.That(Regex.Match(html, "<option value=\"" + action + "\"[^>]*>").Value, Does.Contain("disabled"), action);
            Assert.That(html, Does.Contain("No vendor invoices").And.Contain("No goods have been received"));
            Assert.That(html, Does.Contain("id=\"order-finance-title\"").And.Contain("name=\"Finance.Action\""));
        });
    }

    [Test]
    public async Task Purchase_action_panel_groups_previews_disables_unavailable_actions_and_explains_empty_records()
    {
        var number = "AVAIL-V-" + Guid.NewGuid().ToString("N")[..8];
        await Master("vendors", number, "Availability vendor");
        var path = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15"
        });
        var html = await Get(path);
        var logisticsEnd = html.IndexOf("</section>", html.IndexOf("class=\"order-logistics\"", StringComparison.Ordinal), StringComparison.Ordinal);
        var panelStart = html.IndexOf("class=\"decision-action department-action order-operation\"", StringComparison.Ordinal);
        var invoiceStart = html.IndexOf("<h2 id=\"related-invoices\"", StringComparison.Ordinal);
        var panel = html[panelStart..invoiceStart];
        var receiptStart = html.IndexOf("<h2 id=\"physical-receipts\"", StringComparison.Ordinal);
        Assert.Multiple(() =>
        {
            Assert.That(logisticsEnd, Is.LessThan(panelStart), "The operation panel must not be nested in Logistics.");
            Assert.That(panel, Does.Contain("Action availability and current previews").And.Contain("SubmitPurchaseOrder"));
            Assert.That(panel, Does.Not.Contain("Where to go next").And.Not.Contain("id=\"workflow-hint-title\"").And.Not.Contain("A learning suggestion from current facts"));
            Assert.That(Hidden(OperationFormHtml(html, "order-operation-title"), "Input.Action"), Is.Not.EqualTo("Cancel"));
            Assert.That(Regex.Match(panel, """<option value="Receive"[^>]*>""").Value, Does.Contain("disabled"));
            Assert.That(Regex.Match(panel, """<option value="Revise"[^>]*>""").Value, Does.Contain("disabled"));
            Assert.That(Regex.Match(panel, """<option value="Cancel"[^>]*>""").Value, Does.Not.Contain("disabled"));
            Assert.That(html[invoiceStart..receiptStart], Does.Contain("No vendor invoices").And.Contain("#add-line-title"));
            Assert.That(html[receiptStart..], Does.Contain("No goods have been received").And.Contain("#add-line-title"));
        });
        // Old links and failed POSTs can still render their selected form, but cannot advertise execution.
        var explicitHtml = await Get(path + "?operation=Receive");
        var explicitForm = OperationFormHtml(explicitHtml, "order-operation-title");
        Assert.That(explicitForm, Does.Contain("Unavailable now"));
        Assert.That(Regex.Match(explicitForm, """<button type="submit"[^>]*>""").Value, Does.Contain("disabled"));
        Assert.That(Hidden(explicitForm, "Input.Action"), Is.EqualTo("Receive"));
        Assert.That(Regex.Match(explicitHtml, "<h2 id=\"order-operation-title\"[^>]*>([^<]+)</h2>").Groups[1].Value, Is.EqualTo("Receive line quantity"));
        var alternative = await Get(path + "?operation=Cancel");
        Assert.That(Regex.Match(alternative, "<h2 id=\"order-operation-title\"[^>]*>([^<]+)</h2>").Groups[1].Value, Is.EqualTo("Cancel purchase order"));
    }
}
