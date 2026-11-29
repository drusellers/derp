using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static string OperationFormHtml(string html, string heading) =>
        Regex.Match(html, "<form\\b[^>]*aria-labelledby=\"" + heading + "\".*?</form>", RegexOptions.Singleline).Value;

    private static void AssertOperationFields(string form, string fields)
    {
        var names = Regex.Matches(form, "name=\"Input\\.([^\"]+)\"").Select(match => match.Groups[1].Value).Where(name => name != "ExpectedVersion");
        Assert.Multiple(() =>
        {
            Assert.That(form, Is.Not.Empty);
            Assert.That(form, Does.Contain("class=\"decision-action__form\"").And.Contain("name=\"__RequestVerificationToken\""));
            Assert.That(form, Does.Not.Contain("Execute operation"));
            Assert.That(names, Is.EquivalentTo(fields.Split(',', StringSplitOptions.RemoveEmptyEntries).Concat(["Action", "CommandId"])));
        });
    }

    private async Task AssertInvoiceOperationForms(string path, bool sales)
    {
        var fund = sales ? "ReceiptNumber" : "PaymentNumber";
        foreach (var (action, fields) in new[] { ("Post", "Date"), ("Cancel", "Reason"), ("Apply", "Date," + fund + ",Amount") })
        {
            var html = await Get(path + "?operation=" + action);
            var form = OperationFormHtml(html, "invoice-operation-title");
            AssertOperationFields(form, fields);
            Assert.That(Hidden(form, "Input.Action"), Is.EqualTo(action));
            Assert.That(html, Does.Contain("Decision-graph action").And.Contain("data-operation-selector"));
        }
        var apply = OperationFormHtml(await Get(path + "?operation=Apply"), "invoice-operation-title");
        var command = Hidden(apply, "Input.CommandId");
        var fundNumber = sales
            ? Regex.Match(apply, "<option value=\"([^\"]+)\"").Groups[1].Value
            : "RETAIN-ME";
        Assert.That(fundNumber, Is.Not.Empty);
        using var invalid = await Post(path, new()
        {
            ["Input.CommandId"] = command, ["Input.Action"] = "Apply", ["Input.Date"] = "2026-01-15",
            ["Input." + fund] = fundNumber, ["Input.Amount"] = "bad-amount",
        });
        var retry = OperationFormHtml(await invalid.Content.ReadAsStringAsync(), "invoice-operation-title");
        Assert.That(Hidden(retry, "Input.CommandId"), Is.EqualTo(command));
        Assert.That(Hidden(retry, "Input.Action"), Is.EqualTo("Apply"));
        Assert.That(retry, Does.Contain(fundNumber).And.Contain("bad-amount"));
        if (sales)
            Assert.That(retry, Does.Match("<option[^>]*selected=\"selected\"[^>]*value=\"" + fundNumber + "\"|<option[^>]*value=\"" + fundNumber + "\"[^>]*selected=\"selected\""));
        AssertOperationFields(retry, "Date," + fund + ",Amount");
        using var unknown = await client.GetAsync(path + "?operation=Unknown");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("Submit", "")]
    [TestCase("Revise", "")]
    [TestCase("Close", "")]
    [TestCase("Cancel", "Reason")]
    [TestCase("ChangeLine", "LineNumber,Quantity,Price")]
    [TestCase("PreviewSchedule", "LineNumber,WarehouseCode,Date")]
    [TestCase("Schedule", "LineNumber,WarehouseCode,Date")]
    [TestCase("Receive", "")]
    [TestCase("AssignPayment", "PaymentId,PaymentMethod")]
    [TestCase("PrepareInvoice", "Date,VendorInvoiceNumber,FreightAmount,TaxAmount,DueDate,PaymentTermCode")]
    public async Task Purchase_order_operation_has_only_its_own_fields(string action, string fields)
    {
        var number = "OP-V-" + Guid.NewGuid().ToString("N")[..8];
        await Master("vendors", number, "Operation form vendor");
        var path = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = number, ["Input.Date"] = "2026-01-15",
        });
        var locationCode = "OP-L-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        if (action is "Receive" or "Schedule" or "PreviewSchedule")
            await Master("warehouses", locationCode, "Operation receiving warehouse");
        var html = await Get(path + "?operation=" + action);
        var form = OperationFormHtml(html, "order-operation-title");
        if (action == "Receive")
        {
            Assert.That(form, Is.Empty);
            Assert.That(html, Does.Contain("/warehouse/purchase-orders/" + path.Split('/').Last()).And.Contain("Open bin receiving"));
            using var redirect = await Post(path, new() { ["Input.Action"] = "Receive", ["Input.CommandId"] = Guid.NewGuid().ToString() });
            Assert.That(await AssertRedirect(redirect), Is.EqualTo("/warehouse/purchase-orders/" + path.Split('/').Last()));
            return;
        }
        if (action is "Receive" or "Schedule" or "PreviewSchedule")
        {
            var select = Regex.Match(form, """<select\b[^>]*name="Input.WarehouseCode"[^>]*>.*?</select>""", RegexOptions.Singleline).Value;
            Assert.That(WebUtility.HtmlDecode(select), Does.Contain("Select a warehouse").And.Contain("value=\"" + locationCode + "\"")
                .And.Contain(locationCode + " · Operation receiving warehouse"));
            Assert.That(form, Does.Not.Match("<input\\b[^>]*name=\"Input.WarehouseCode\""));
        }
        AssertOperationFields(form, fields);
        Assert.That(Hidden(form, "Input.Action"), Is.EqualTo(action));
        var add = OperationFormHtml(html, "add-line-title");
        Assert.That(Hidden(add, "Input.CommandId"), Is.Not.EqualTo(Hidden(form, "Input.CommandId")));
        var ids = Regex.Matches(html, "\\bid=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
        using var unknown = await client.GetAsync(path + "?operation=Unknown");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Customer_invoice_can_be_cancelled_from_its_focused_form_without_an_unrelated_date()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await Master("customers", "CANCEL-C-" + suffix, "Cancel customer");
        await Master("items", "CANCEL-I-" + suffix, "Cancel item");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "CANCEL-C-" + suffix, ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "CANCEL-I-" + suffix, ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        var invoice = await OrderAction(sale, "PrepareInvoice");
        var form = OperationFormHtml(await Get(invoice + "?operation=Cancel"), "invoice-operation-title");
        using var response = await Post(invoice, new()
        {
            ["Input.CommandId"] = Hidden(form, "Input.CommandId"), ["Input.Action"] = "Cancel", ["Input.Reason"] = "Entered in error",
        });
        await AssertRedirect(response);
        Assert.That(await Get(invoice), Does.Contain("Cancelled"));
        await AssertLearningHint(invoice, "Return to the source order");
    }

    private async Task AssertFundOperationForm(string path)
    {
        var html = await Get(path);
        var form = OperationFormHtml(html, "post-fund-title");
        Assert.That(form, Does.Contain("decision-action__form").And.Contain("name=\"Date\""));
        var receipt = path.StartsWith("/order-to-cash/receipts/", StringComparison.Ordinal);
        var command = Hidden(form, "CommandId", required: !receipt);
        using var invalid = await Post(path, new() { ["CommandId"] = command, ["Date"] = "bad-date" });
        var retry = OperationFormHtml(await invalid.Content.ReadAsStringAsync(), "post-fund-title");
        Assert.That(Hidden(retry, "CommandId", required: !receipt), Is.EqualTo(command));
        Assert.That(retry, Does.Contain("bad-date"));
        using var missingCommand = await Post(path, new() { ["Date"] = "2026-01-15" });
        if (receipt) await AssertRedirect(missingCommand);
        else Assert.That(await missingCommand.Content.ReadAsStringAsync(), Does.Contain("A command ID and accounting date are required."));
    }
}
