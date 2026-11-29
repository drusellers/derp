using System.Text.Json;

namespace DERP.CLI.Tests;

public sealed partial class SalesCommandPostgresTests
{
    [Test]
    public async Task Freight_CLI_supports_setup_defaults_fixed_quote_history_and_manual_override()
    {
        var postal = JsonSerializer.Serialize(new { name = "Warehouse", line1 = "100 Example Lane", city = "Austin", region = "TX", postalCode = "78701", countryCode = "US" });
        var origin = await Ok("warehouse", "create", "--code", "FREIGHT", "--name", "Origin", "--address-json", postal);
        await Ok("config", "set", "Freight:DefaultOriginWarehouseId", "--value", origin.GetProperty("id").GetString()!);
        var destination = JsonSerializer.Serialize(new { id = Id(), code = "MAIN", address = new { name = "Receiver", line1 = "1 Main St", city = "Austin", region = "TX", postalCode = "78701", countryCode = "US" } });
        Assert.That((await Run(["sales", "address", "set-ship-to", "--customer", "ACME", "--file", "-"], destination)).Code, Is.Zero);
        var (order, _) = await Order();
        var command = Id();
        await Ok("sales", "order", "quote-freight", order, "--command-id", command, "--ship-to", "MAIN", "--ship-date", Date);
        await Ok("config", "set", "Freight:DefaultService", "--value", "one-day");
        await Ok("sales", "order", "quote-freight", order, "--command-id", command, "--ship-to", "MAIN", "--ship-date", Date);
        var history = await Ok("sales", "order", "freight", order);
        Assert.That(history.GetProperty("calculations").GetArrayLength(), Is.EqualTo(1));
        Assert.That(history.GetProperty("calculations")[0].GetProperty("amount").GetDecimal(), Is.EqualTo(10));
        await Ok("sales", "order", "delivery", order, "--command-id", Id(), "--ship-to", "MAIN", "--shipping", "0");
        history = await Ok("sales", "order", "freight", order);
        Assert.That(history.GetProperty("currentId").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(history.GetProperty("calculations").GetArrayLength(), Is.EqualTo(1));
    }
}
