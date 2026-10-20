using System.Text.Json;

namespace DERP.CLI.Tests;

public sealed partial class SalesCommandPostgresTests
{
    [Test]
    public async Task Customer_addresses_tax_shipping_and_split_invoice_posting_are_exposed_in_CLI()
    {
        await Ok("gl", "account", "create", "2200", "--name", "Tax payable", "--type", "Liability");
        await Ok("gl", "account", "create", "4100", "--name", "Freight revenue", "--type", "Revenue");
        await Ok("config", "set", "Sales:Accounts:TaxPayable", "--value", "2200");
        await Ok("config", "set", "Sales:Accounts:ShippingRevenue", "--value", "4100");
        await Ok("config", "set", "Tax:Stub:Rates", "--value", "[{\"jurisdiction\":\"Test\",\"taxType\":\"sales\",\"rate\":0.1}]");
        var id = Id();
        var address = JsonSerializer.Serialize(new { id, code = "MAIN", address = new { name = "Receiver", line1 = "1 Main St", city = "Austin", region = "TX", postalCode = "78701", countryCode = "US" } });
        var saved = await Run(["sales", "address", "set-ship-to", "--customer", "ACME", "--file", "-"], address);
        Assert.That(saved.Code, Is.Zero, saved.Error + saved.Output);
        var listed = await Ok("sales", "address", "list", "--customer", "ACME");
        Assert.That(listed.GetProperty("shipTos").GetArrayLength(), Is.EqualTo(1));
        var (order, line) = await Order();
        await Ok("sales", "order", "delivery", order, "--command-id", Id(), "--ship-to", "MAIN", "--shipping", "5");
        var command = Id();
        await Ok("sales", "order", "calculate-tax", order, "--command-id", command);
        await Ok("sales", "order", "calculate-tax", order, "--command-id", command);
        var tax = await Ok("sales", "order", "tax", order);
        Assert.That(tax.GetProperty("order").GetProperty("total").GetDecimal(), Is.EqualTo(115.5m));
        Assert.That(tax.GetProperty("calculations").GetArrayLength(), Is.EqualTo(1));
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        var invoice = await Prepare(order, line, 4);
        var last = await Prepare(order);
        Assert.That(invoice.GetProperty("total").GetDecimal() + last.GetProperty("total").GetDecimal(), Is.EqualTo(115.5m));
        await Ok("ar", "invoice", "post", invoice.GetProperty("id").GetString()!, "--date", Date);
        await Ok("ar", "invoice", "post", last.GetProperty("id").GetString()!, "--date", Date);
        Assert.That((await Ok("ar", "reconcile", "--as-of", Date)).GetProperty("difference").GetDecimal(), Is.Zero);
    }
}
