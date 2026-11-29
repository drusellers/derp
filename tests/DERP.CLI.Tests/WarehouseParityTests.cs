using System.Text.Json;

namespace DERP.CLI.Tests;

public sealed partial class SalesCommandPostgresTests
{
    [Test, Category("WarehouseParity")]
    public async Task CLI_bins_allocations_release_and_shipping_use_the_shared_boundaries()
    {
        var warehouse = await Ok("warehouse", "show", "MAIN");
        var bin = await Ok("warehouse", "bin", "create", "SECOND", "--warehouse", "MAIN", "--name", "Second bin",
            "--warehouse-version", warehouse.GetProperty("version").GetString()!);
        Assert.That(bin.GetProperty("code").GetString(), Is.EqualTo("SECOND"));
        await Ok("stock", "transfer", "--id", Id(), "--item", "WIDGET", "--from", "MAIN", "--to", "MAIN", "--to-bin", "SECOND",
            "--quantity", "1", "--date", Date, "--reason", "Move to second bin");
        var (order, line) = await Order();
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        await Ok("sales", "order", "schedule", order, "--line", line, "--warehouse", "MAIN", "--need-date", Date, "--command-id", Id());
        var grantId = Id();
        var allocated = await Run(["sales", "order", "allocate", order, "--id", grantId, "--file", "-"], Shipping(line, 6));
        Assert.That(allocated.Code, Is.Zero, allocated.Error);
        var grant = JsonDocument.Parse(allocated.Output).RootElement[0].GetProperty("id").GetString()!;
        var position = await Ok("stock", "on-hand", "--item", "WIDGET", "--warehouse", "MAIN", "--bin", "DEFAULT");
        Assert.That(position.GetProperty("position").GetProperty("allocated").GetDecimal(), Is.EqualTo(6));
        var blocked = await Run(["stock", "issue", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--quantity", "4", "--date", Date, "--reason", "Cannot steal grants"]);
        Assert.That(blocked.Code, Is.EqualTo(2));
        var release = await Run(["sales", "order", "release", order, "--id", Id(), "--file", "-", "--reason", "Partial release"],
            JsonSerializer.Serialize(new[] { new { grantId = grant, quantity = 4 } }));
        Assert.That(release.Code, Is.Zero, release.Error);
        await Ship(order, line, 2, allocate: false);
        var quick = await Run(["sales", "order", "allocate-and-ship", order, "--id", Id(), "--file", "-", "--date", Date],
            JsonSerializer.Serialize(new[] { new { orderLineId = line, warehouse = "MAIN", bin = "SECOND", quantity = 1 } }));
        Assert.That(quick.Code, Is.Zero, quick.Error);
        Assert.That((await Ok("sales", "order", "allocations", order)).GetArrayLength(), Is.Zero);
        Assert.That((await Ok("stock", "on-hand", "--item", "WIDGET", "--warehouse", "MAIN")).GetProperty("onHand").GetDecimal(), Is.EqualTo(7));
        Assert.That((await Run(["stock", "receive", "--id", Id(), "--item", "WIDGET", "--warehouse", "MAIN", "--bin", "MISSING", "--quantity", "1", "--date", Date, "--reason", "No fallback"])).Code, Is.EqualTo(3));
        warehouse = await Ok("warehouse", "show", "MAIN");
        await Ok("warehouse", "bin", "default", "SECOND", "--warehouse", "MAIN", "--warehouse-version", warehouse.GetProperty("version").GetString()!);
        var bins = await Ok("warehouse", "bin", "list", "--warehouse", "MAIN");
        Assert.That(bins.EnumerateArray().Single(b => b.GetProperty("code").GetString() == "SECOND").GetProperty("isDefault").GetBoolean(), Is.True);
    }
}
