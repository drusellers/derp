using System.Net;
using System.Text.RegularExpressions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Sales_order_places_draft_line_command_first_and_hides_premature_logistics()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await Master("customers", "PANEL-C-" + suffix, "Action panel customer");
        await Master("items", "PANEL-I-" + suffix, "Action panel item");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PANEL-C-" + suffix, ["Input.Date"] = "2026-01-15",
        });
        var html = await Get(sale);
        var addForm = Regex.Match(html, """<form\b[^>]*aria-labelledby="add-line-title".*?</form>""", RegexOptions.Singleline).Value;
        var operationForm = Regex.Match(html, """<form\b[^>]*aria-labelledby="order-operation-title".*?</form>""", RegexOptions.Singleline).Value;
        Assert.Multiple(() =>
        {
            Assert.That(addForm, Is.Not.Empty);
            Assert.That(operationForm, Is.Not.Empty);
            Assert.That(addForm, Does.Contain("value=\"AddLine\"").And.Contain("name=\"Input.ItemNumber\""));
            Assert.That(addForm, Does.Contain("name=\"__RequestVerificationToken\""));
            Assert.That(html, Does.Not.Contain("value=\"Ship\"").And.Contain("value=\"PrepareInvoice\""));
            Assert.That(operationForm, Does.Contain("value=\"Submit\"").And.Not.Contain("name=\"Input.Quantity\""));
            Assert.That(operationForm, Does.Not.Contain("value=\"AddLine\"").And.Not.Contain("name=\"Input.ItemNumber\""));
            Assert.That(Hidden(addForm, "Input.CommandId"), Is.Not.EqualTo(Hidden(operationForm, "Input.CommandId")));
            Assert.That(html.IndexOf("Agreed order lines", StringComparison.Ordinal), Is.LessThan(html.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal)));
            Assert.That(html, Does.Not.Contain("id=\"logistics-title\"").And.Not.Contain("id=\"order-delivery\""));
            Assert.That(html.IndexOf("id=\"add-line-title\"", StringComparison.Ordinal), Is.LessThan(html.IndexOf("id=\"order-operation-title\"", StringComparison.Ordinal)));
        });
        var ids = Regex.Matches(html, "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length), "Each field needs a unique label target.");

        var command = Hidden(addForm, "Input.CommandId");
        using (var invalid = await Post(sale, new()
        {
            ["Input.CommandId"] = command, ["Input.Action"] = "AddLine",
            ["Input.ItemNumber"] = "PANEL-I-" + suffix, ["Input.Quantity"] = "2", ["Input.Price"] = "bad-price",
        }))
        {
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var retryHtml = await invalid.Content.ReadAsStringAsync();
            var retryForm = Regex.Match(retryHtml, """<form\b[^>]*aria-labelledby="add-line-title".*?</form>""", RegexOptions.Singleline).Value;
            Assert.That(Hidden(retryForm, "Input.CommandId"), Is.EqualTo(command));
            Assert.That(retryForm, Does.Contain("bad-price"));
            var otherForm = Regex.Match(retryHtml, """<form\b[^>]*aria-labelledby="order-operation-title".*?</form>""", RegexOptions.Singleline).Value;
            Assert.That(Hidden(otherForm, "Input.CommandId"), Is.Not.EqualTo(command));
        }
        await OrderAction(sale, "AddLine", new()
        {
            ["Input.CommandId"] = command, ["Input.ItemNumber"] = "PANEL-I-" + suffix, ["Input.Quantity"] = "2",
        });
        await OrderAction(sale, "Submit");
        Assert.That(await Get(sale), Does.Not.Contain("id=\"add-line-title\""));
    }

    [TestCase("Submit", "")]
    [TestCase("Revise", "")]
    [TestCase("Close", "")]
    [TestCase("Cancel", "Reason")]
    [TestCase("ChangeLine", "LineNumber,Quantity,Price")]
    [TestCase("Schedule", "LineNumber,WarehouseCode,Date")]
    [TestCase("Ship", "")]
    [TestCase("AssignPayment", "PaymentId,PaymentMethod")]
    [TestCase("PrepareInvoice", "Date,DueDate,PaymentTermCode")]
    public async Task Sales_operation_form_only_contains_fields_for_the_selected_action(string action, string fields)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        await Master("customers", "FOCUS-C-" + suffix, "Focused form customer");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "FOCUS-C-" + suffix, ["Input.Date"] = "2026-01-15",
        });
        var locationCode = "FOCUS-L-" + suffix.ToUpperInvariant();
        if (action is "Schedule" or "Ship")
        {
            await Master("warehouses", locationCode, "Focused form warehouse");
            await Master("items", locationCode, "Focused form item");
            await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = locationCode, ["Input.Quantity"] = "1", ["Input.Price"] = "0" });
            await OrderAction(sale, "Submit");
        }
        var html = await Get(sale + "?operation=" + action);
        if (action == "Ship")
        {
            Assert.That(html, Does.Contain("/warehouse/orders/" + sale.Split('/').Last()).And.Not.Contain("name=\"Input.WarehouseCode\""));
            var (page, inputs) = await WarehouseForm(sale, action, new()
                { ["Input.WarehouseCode"] = locationCode, ["Input.Quantity"] = "1" });
            var workspace = await Get(page);
            inputs["Input.CommandId"] = Hidden(workspace, "Input.CommandId");
            inputs["Input.Selections[0].Quantity"] = "not-a-quantity";
            using var invalid = await Post(page, inputs);
            var retry = await invalid.Content.ReadAsStringAsync();
            Assert.That(Hidden(retry, "Input.CommandId"), Is.EqualTo(inputs["Input.CommandId"]));
            Assert.That(retry, Does.Contain("not-a-quantity").And.Contain(locationCode).And.Not.Contain("Input.Price").And.Not.Contain("Input.PaymentId"));
            return;
        }
        var form = Regex.Match(html, """<form\b[^>]*aria-labelledby="order-operation-title".*?</form>""", RegexOptions.Singleline).Value;
        var actual = Regex.Matches(form, "name=\"Input\\.([^\"]+)\"").Select(match => match.Groups[1].Value).ToArray();
        var expected = fields.Split(',', StringSplitOptions.RemoveEmptyEntries).Concat(["Action", "CommandId"]);
        Assert.Multiple(() =>
        {
            Assert.That(actual, Is.EquivalentTo(expected));
            Assert.That(Hidden(form, "Input.Action"), Is.EqualTo(action));
            Assert.That(form, Does.Contain("name=\"__RequestVerificationToken\""));
            Assert.That(form, Does.Not.Contain("Execute operation"));
            Assert.That(html, Does.Contain("data-operation-selector").And.Contain("Show form"));
        });
        using var unknown = await client.GetAsync(sale + "?operation=NotAnOperation");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        if (action is "Schedule" or "Ship")
        {
            var select = Regex.Match(form, """<select\b[^>]*name="Input.WarehouseCode"[^>]*>.*?</select>""", RegexOptions.Singleline).Value;
            Assert.That(select, Does.Contain("Select a warehouse").And.Contain($"value=\"{locationCode}\"").And.Contain("Focused form warehouse"));
            Assert.That(form, Does.Not.Match("<input\\b[^>]*name=\"Input.WarehouseCode\""));
        }

        if (action == "Ship")
        {
            var command = Hidden(form, "Input.CommandId");
            using var invalid = await Post(sale, new()
            {
                ["Input.CommandId"] = command, ["Input.Action"] = action,
                ["Input.LineNumber"] = "1", ["Input.Quantity"] = "not-a-quantity",
                ["Input.WarehouseCode"] = locationCode, ["Input.Date"] = "2026-01-15",
            });
            var errorHtml = await invalid.Content.ReadAsStringAsync();
            var retryForm = Regex.Match(errorHtml, """<form\b[^>]*aria-labelledby="order-operation-title".*?</form>""", RegexOptions.Singleline).Value;
            Assert.That(Hidden(retryForm, "Input.Action"), Is.EqualTo(action));
            Assert.That(Hidden(retryForm, "Input.CommandId"), Is.EqualTo(command));
            Assert.That(retryForm, Does.Contain("not-a-quantity").And.Contain(locationCode));
            var locationSelect = Regex.Match(retryForm, """<select\b[^>]*name="Input.WarehouseCode"[^>]*>.*?</select>""", RegexOptions.Singleline).Value;
            var selected = Regex.Match(locationSelect, """<option\b[^>]*selected[^>]*>.*?</option>""", RegexOptions.Singleline).Value;
            Assert.That(selected, Does.Contain(locationCode));
            Assert.That(retryForm, Does.Not.Contain("Input.Price").And.Not.Contain("Input.PaymentId"));
        }
    }
}
