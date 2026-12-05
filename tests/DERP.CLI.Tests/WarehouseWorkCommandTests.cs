using System.Text.Json;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI.Tests;

public sealed partial class SalesCommandPostgresTests
{
    [Test]
    public async Task Warehouse_work_CLI_supports_retry_safe_packing_without_picking_and_dispatch()
    {
        var (order, line) = await Order();
        await Ok("sales", "order", "submit", order, "--command-id", Id());
        await Ok("sales", "order", "schedule", order, "--line", line, "--warehouse", "MAIN", "--need-date", Date, "--command-id", Id());
        var warehouse = await contexts.OfType<WarehouseDbContext>().Single().Warehouses.SingleAsync();
        async Task<JsonElement> Json(object value, params string[] args)
        {
            var result = await Run(args, JsonSerializer.Serialize(value));
            Assert.That(result.Code, Is.Zero, result.Output + result.Error);
            return JsonDocument.Parse(result.Output).RootElement.Clone();
        }
        var grants = await Json(new[] { new { orderLineId = line, warehouse = "MAIN", quantity = 2 } },
            "sales", "order", "allocate", order, "--id", Id(), "--file", "-");
        var id = Id(); var createId = Id();
        var request = new { orderId = order, warehouseId = warehouse.Id, allocations = new[] { new { grantId = grants[0].GetProperty("id"), quantity = 2 } }, picking = false, packing = true };
        var shipment = await Json(request, "warehouse-work", "create", id, "--id", createId, "--file", "-");
        var replay = await Json(request, "warehouse-work", "create", id, "--id", createId, "--file", "-");
        Assert.That(replay.GetProperty("number").GetString(), Is.EqualTo(shipment.GetProperty("number").GetString()));
        shipment = await Ok("warehouse-work", "release", id, "--id", Id(), "--version", shipment.GetProperty("version").GetString()!);
        var cartonId = Id();
        async Task<JsonElement> Change(string verb, object request) => await Json(request, "warehouse-work", verb, id,
            "--id", Id(), "--version", shipment.GetProperty("version").GetString()!, "--file", "-");
        shipment = await Change("add-carton", new { cartonId, label = "CLI-CARTON" });
        shipment = await Change("pack", new { cartonId, lineId = shipment.GetProperty("lines")[0].GetProperty("id"), quantity = 2 });
        shipment = await Change("close-carton", new { cartonId, closed = true });
        shipment = await Ok("warehouse-work", "ready", id, "--id", Id(), "--version", shipment.GetProperty("version").GetString()!);
        shipment = await Change("dispatch", new { date = Date });
        Assert.That(shipment.GetProperty("status").GetString(), Is.EqualTo("Dispatched"));
        var detail = await Ok("warehouse-work", "get", id);
        Assert.That(detail.GetProperty("pickTicket").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(detail.GetProperty("shipment").GetProperty("cartons")[0].GetProperty("label").GetString(), Is.EqualTo("CLI-CARTON"));
        Assert.That((await Ok("warehouse-work", "outbound-queue", warehouse.Id.ToString())).GetArrayLength(), Is.Zero);
    }
}
