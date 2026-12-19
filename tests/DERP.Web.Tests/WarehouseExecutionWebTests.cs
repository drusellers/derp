using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.ApplicationComposition;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DERP.Migrations;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class PackingSlipDeniedReader : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(operation != "ReadOrder");
    }

    [Test, Category("WarehouseWeb")]
    public async Task Outbound_work_pages_and_API_support_picking_packing_dispatch_and_antiforgery()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customerPath = await Master("customers", "XC" + suffix, "Execution customer");
        var itemPath = await Master("items", "XI" + suffix, "Execution item");
        var warehousePath = await Master("warehouses", "XW" + suffix, "Execution warehouse");
        var warehouseId = WarehousePathId(warehousePath); var itemId = WarehousePathId(itemPath);
        await WarehouseNetTerms(WarehousePathId(customerPath), false, suffix);
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "XC" + suffix, ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "XI" + suffix, ["Input.Quantity"] = "3", ["Input.Price"] = "5" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "XW" + suffix });
        var orderId = WarehousePathId(sale);
        await using var db = new WarehouseDbContext(ModuleContexts.Options<WarehouseDbContext>("warehouse", connectionString));
        var warehouse = await db.Warehouses.Include(w => w.Bins).SingleAsync(w => w.Id == warehouseId);
        var staging = warehouse.AddBin("STAGE", "Staging"); await db.SaveChangesAsync();
        await using var source = NpgsqlDataSource.Create(connectionString);
        var stock = new StockOperations(source, new WarehouseActor(), TimeProvider.System, new WarehouseAccess(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new WarehouseActor()));
        await stock.Receive(Guid.NewGuid(), itemId, warehouse.DefaultBinId, 3, new(2026, 1, 15), "Opening execution stock");
        var fulfillmentPath = "/warehouse/orders/" + orderId;
        var fulfillment = await Get(fulfillmentPath);
        using (var allocated = await Post(fulfillmentPath, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Allocate",
            ["Input.Selections[0].LineId"] = Hidden(fulfillment, "Input.Selections[0].LineId"),
            ["Input.Selections[0].BinId"] = warehouse.DefaultBinId.ToString(), ["Input.Selections[0].Quantity"] = "3"
        })) await AssertRedirect(allocated);
        var newPath = "/warehouse/orders/" + orderId + "/outbound/new";
        var createHtml = await Get(newPath); var shipmentId = Guid.Parse(Hidden(createHtml, "Input.ShipmentId"));
        using (var created = await Post(newPath, new()
        {
            ["Input.CommandId"] = Hidden(createHtml, "Input.CommandId"), ["Input.ShipmentId"] = shipmentId.ToString(),
            ["Input.WarehouseId"] = warehouseId.ToString(), ["Input.Picking"] = "true", ["Input.Packing"] = "true",
            ["Input.StagingBinId"] = staging.Id.ToString(), ["Input.Allocations[0].GrantId"] = Hidden(createHtml, "Input.Allocations[0].GrantId"),
            ["Input.Allocations[0].Quantity"] = "3"
        })) await AssertRedirect(created);
        var path = "/warehouse/outbound/" + shipmentId;
        Assert.That(await Get(path), Does.Contain("OUT").And.Contain("PICK").And.Contain("Release work"));
        using (var rejected = await client.PostAsJsonAsync("/api/wms/warehouse/outbound/" + shipmentId + "/release",
            new { commandId = Guid.NewGuid(), expectedVersion = Guid.NewGuid() }))
            Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        async Task Action(string action)
        {
            var html = await Get(path);
            using var response = await Post(path, new()
            {
                ["Input.CommandId"] = Hidden(html, "Input.CommandId"), ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
                ["Input.Action"] = action, ["Input.Date"] = "2026-01-15", ["Input.Reason"] = "Execution web test"
            });
            await AssertRedirect(response);
        }
        await Action("Release"); await Action("Claim"); await Action("Start");
        Assert.That(await Get("/warehouse/work?warehouseId=" + warehouseId), Does.Contain("InProgress").And.Contain("Execution policy"));
        Assert.That(await Get(path), Does.Contain("name=\"Input.Action\" value=\"Confirm\""));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using var detail = await client.GetFromJsonAsync<JsonDocument>("/api/wms/warehouse/outbound/" + shipmentId);
            var data = detail!.RootElement.GetProperty("data");
            var version = data.GetProperty("shipment").GetProperty("version").GetGuid();
            var lineId = data.GetProperty("shipment").GetProperty("lines")[0].GetProperty("id").GetGuid();
            var grantId = data.GetProperty("allocations")[0].GetProperty("id").GetGuid();
            var root = "/api/wms/warehouse/outbound/" + shipmentId;
            async Task<JsonElement> Command(string suffix, object request)
            {
                using var response = await client.PostAsJsonAsync(root + suffix, request);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.GetProperty("data").Clone();
            }
            var registration = DerpModules.CreateRegistry().GetBusinessCapability(new("wms.warehouse-execution.confirm-pick"));
            var operationId = registration.Operations.Single().Id;
            var observed = new ConcurrentQueue<(string? Capability, string? Interface, string? Host)>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == OperationExecution.SourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStopped = activity =>
                {
                    if (Equals(activity.GetTagItem("derp.operation.id"), operationId))
                        observed.Enqueue((activity.GetTagItem("derp.capability.id") as string, activity.GetTagItem("derp.interface") as string,
                            activity.GetTagItem("derp.host") as string));
                }
            };
            ActivitySource.AddActivityListener(listener);
            var pickCommand = Guid.NewGuid();
            const string reason = "Pick confirmation";
            var picked = await Command("/confirm-pick", new { commandId = pickCommand, expectedVersion = version, lineId, grantId, kind = 0, quantity = 3, date = "2026-01-15", reason });
            // Replay the exact same command through the Razor form: no second movement or version change.
            using (var replay = await Post(path, new()
            {
                ["Input.Action"] = "Confirm", ["Input.CommandId"] = pickCommand.ToString(), ["Input.ExpectedVersion"] = version.ToString(),
                ["Input.LineId"] = lineId.ToString(), ["Input.GrantId"] = grantId.ToString(), ["Input.Kind"] = "0",
                ["Input.Quantity"] = "3", ["Input.Date"] = "2026-01-15", ["Input.Reason"] = reason
            })) await AssertRedirect(replay);
            Assert.That(observed.ToArray(), Is.EqualTo(new[]
            {
                (registration.Capability.Id.Value, "http", "server"),
                (registration.Capability.Id.Value, "browser", "server")
            }));
            var cartonId = Guid.NewGuid();
            var carton = await Command("/cartons", new { commandId = Guid.NewGuid(), expectedVersion = picked.GetProperty("version"), cartonId, label = "WEB-CARTON" });
            var packed = await Command("/pack", new { commandId = Guid.NewGuid(), expectedVersion = carton.GetProperty("version"), cartonId, lineId, quantity = 3 });
            var closed = await Command("/close-carton", new { commandId = Guid.NewGuid(), expectedVersion = packed.GetProperty("version"), cartonId, closed = true });
            await Command("/ready", new { commandId = Guid.NewGuid(), expectedVersion = closed.GetProperty("version") });
            await Action("Dispatch");
            Assert.That(await stock.OnHand(itemId, staging.Id), Is.Zero);
            using (var legacy = await client.GetAsync(path + "?packingSlip=true"))
            {
                Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
                Assert.That(legacy.Headers.Location?.ToString(), Is.EqualTo(path + "/packing-slip"));
            }
            var slip = await Get(path + "/packing-slip");
            Assert.That(slip, Does.Contain("href=\"" + path + "\""));
            using (var rejected = await client.PostAsync(path + "/packing-slip", new FormUrlEncodedContent(new Dictionary<string, string>())))
                Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
            Assert.That(slip, Does.Contain("Packing slip").And.Contain("WEB-CARTON").And.Contain("Execution item").And.Contain("Dispatched"));
            Assert.That(slip, Does.Not.Contain("name=\"Input.Action\""));
            await using var deniedHost = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOperationAuthorizer>();
                services.AddSingleton<IOperationAuthorizer, PackingSlipDeniedReader>();
            }));
            using var deniedClient = deniedHost.CreateClient();
            foreach (var destination in new[] { path, path + "/packing-slip", path + "?packingSlip=true" })
                Assert.That((await deniedClient.GetAsync(destination)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), destination);
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }
}
