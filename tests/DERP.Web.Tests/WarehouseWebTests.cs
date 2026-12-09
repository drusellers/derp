using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Migrations;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class WarehouseAccess(string? denied = null) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken cancellationToken = default) => Task.FromResult(operation != denied);
    }
    private sealed class WarehouseActor : ICurrentActor { public string ActorId => "warehouse-web-test"; }
    private static Guid WarehousePathId(string path) => Guid.Parse(System.Text.RegularExpressions.Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);

    private async Task WarehouseNetTerms(Guid partyId, bool vendor, string suffix)
    {
        await using var terms = new DERP.PaymentTerms.PaymentTermsDbContext(ModuleContexts.Options<DERP.PaymentTerms.PaymentTermsDbContext>("payment_terms", connectionString));
        var term = new DERP.PaymentTerms.PaymentTerm("WH" + suffix, "Warehouse net terms", DERP.PaymentTerms.PaymentTermKind.NetDays, 30);
        terms.Add(term); await terms.SaveChangesAsync();
        if (vendor)
        {
            await using var ap = new DERP.Payables.PayablesDbContext(ModuleContexts.Options<DERP.Payables.PayablesDbContext>("payables", connectionString));
            (await ap.FinancialSettings.SingleAsync(p => p.Id == partyId)).Change(term.Id, 1000000); await ap.SaveChangesAsync();
        }
        else
        {
            await using var ar = new DERP.Receivables.ReceivablesDbContext(ModuleContexts.Options<DERP.Receivables.ReceivablesDbContext>("receivables", connectionString));
            (await ar.FinancialSettings.SingleAsync(p => p.Id == partyId)).Change(term.Id, 1000000); await ar.SaveChangesAsync();
        }
    }

    [Test, Category("WarehouseWeb")]
    public async Task Warehouse_bin_maintenance_checks_versions_defaults_antiforgery_and_permissions()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var facilityPath = await Master("warehouses", "WB" + suffix, "Bin maintenance warehouse");
        var id = WarehousePathId(facilityPath);
        var path = $"/warehouse/warehouses/{id}/bins";
        var html = await Get(path);
        Assert.That(html, Does.Contain("DEFAULT").And.Contain("Add bin").And.Contain("__RequestVerificationToken"));
        var initialVersion = Hidden(html, "Version");
        using (var response = await Post(path + "?handler=Add", new()
        { ["Version"] = initialVersion, ["Code"] = "A-01", ["Name"] = "Aisle one" })) await AssertRedirect(response);
        using (var stale = await Post(path + "?handler=Add", new()
        { ["Version"] = initialVersion, ["Code"] = "STALE", ["Name"] = "Stale bin" }))
            Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var db = new WarehouseDbContext(ModuleContexts.Options<WarehouseDbContext>("warehouse", connectionString));
        var bins = await db.Bins.Where(b => b.WarehouseId == id).ToListAsync();
        var added = bins.Single(b => b.Code == "A-01");
        var defaultBin = bins.Single(b => b.Code == "DEFAULT");
        var binPath = "/warehouse/bins/" + defaultBin.Id;
        var edit = await Get(binPath);
        using (var rejected = await Post(binPath, new()
        {
            ["Input.Version"] = Hidden(edit, "Input.Version"), ["Input.WarehouseVersion"] = Hidden(edit, "Input.WarehouseVersion"),
            ["Input.Code"] = "DEFAULT", ["Input.Name"] = "Default bin", ["Input.IsActive"] = "false"
        })) Assert.That(await rejected.Content.ReadAsStringAsync(), Does.Contain("replacement default"));
        using (var missingToken = await client.PostAsync(path + "?handler=Add", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["Version"] = Hidden(await Get(path), "Version"), ["Code"] = "NO-CSRF", ["Name"] = "No token" })))
            Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var changed = await Post(path + "?handler=Default", new()
        { ["Version"] = Hidden(await Get(path), "Version"), ["binId"] = added.Id.ToString() })) await AssertRedirect(changed);
        Assert.That((await db.Warehouses.AsNoTracking().SingleAsync(w => w.Id == id)).DefaultBinId, Is.EqualTo(added.Id));
        Assert.That(await db.Bins.CountAsync(b => b.WarehouseId == id), Is.EqualTo(2));
        Assert.That(await Get(facilityPath), Does.Contain("Bins and default bin"));
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>(); services.AddSingleton<IOperationAuthorizer>(new WarehouseAccess("MaintainWarehouse"));
        }));
        using var denied = deniedFactory.CreateClient();
        var deniedHtml = await denied.GetStringAsync("/warehouse/bins/" + added.Id);
        var values = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Hidden(deniedHtml, "__RequestVerificationToken"),
            ["Input.Version"] = added.Version.ToString(), ["Input.WarehouseVersion"] = Hidden(deniedHtml, "Input.WarehouseVersion"),
            ["Input.Code"] = "DENIED", ["Input.Name"] = "Not allowed", ["Input.IsActive"] = "true"
        };
        using var refusal = await denied.PostAsync("/warehouse/bins/" + added.Id, new FormUrlEncodedContent(values));
        Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test, Category("WarehouseWeb")]
    public async Task Warehouse_order_page_allocates_partially_ships_releases_and_exposes_bin_stock()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var customerPath = await Master("customers", "WC" + suffix, "Warehouse customer");
        var itemPath = await Master("items", "WI" + suffix, "Warehouse item");
        var facilityPath = await Master("warehouses", "WL" + suffix, "Warehouse fulfillment facility");
        var customerId = WarehousePathId(customerPath);
        var itemId = WarehousePathId(itemPath);
        var warehouseId = WarehousePathId(facilityPath);
        await WarehouseNetTerms(customerId, false, suffix);
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "WC" + suffix, ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "WI" + suffix, ["Input.Quantity"] = "10", ["Input.Price"] = "5" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "WL" + suffix });
        var orderId = WarehousePathId(sale);
        var path = "/warehouse/orders/" + orderId;
        await using var db = new WarehouseDbContext(ModuleContexts.Options<WarehouseDbContext>("warehouse", connectionString));
        var binId = await db.Warehouses.Where(w => w.Id == warehouseId).Select(w => w.DefaultBinId).SingleAsync();
        await using var source = NpgsqlDataSource.Create(connectionString);
        var stock = new StockOperations(source, new WarehouseActor(), TimeProvider.System, new WarehouseAccess(), eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(new WarehouseActor()));
        await stock.Receive(Guid.NewGuid(), itemId, binId, 10, new(2026, 1, 15), "Opening warehouse web stock");
        var html = await Get(path);
        Assert.That(html, Does.Contain("Allocate &amp; ship").And.Contain("DEFAULT").And.Contain("Unallocated stock"));
        var lineId = Hidden(html, "Input.Selections[0].LineId");
        Dictionary<string, string> Select(string action, decimal quantity, Guid? command = null) => new()
        {
            ["Input.CommandId"] = (command ?? Guid.NewGuid()).ToString(), ["Input.Action"] = action, ["Input.Date"] = "2026-01-15",
            ["Input.Selections[0].LineId"] = lineId, ["Input.Selections[0].BinId"] = binId.ToString(),
            ["Input.Selections[0].Quantity"] = quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        using (var allocated = await Post(path, Select("Allocate", 6))) await AssertRedirect(allocated);
        Assert.That(await stock.Availability(itemId, binId), Is.EqualTo(new BinStockPosition(10, 6)));
        Assert.That(await Get("/warehouse/stock?WarehouseCode=WL" + suffix), Does.Contain("Warehouse item").And.Contain("Unallocated"));
        Assert.That(await Get("/warehouse/allocations"), Does.Contain("Warehouse item").And.Contain(path));
        Assert.That(await Get(sale), Does.Contain("Allocated").And.Contain(path));
        using (var blocked = await Post(path, Select("Ship", 7)))
            Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("Decision details"));
        var shipment = Guid.NewGuid();
        using (var shipped = await Post(path, Select("Ship", 2, shipment))) await AssertRedirect(shipped);
        using (var replay = await Post(path, Select("Ship", 2, shipment))) await AssertRedirect(replay);
        var grant = await db.OutstandingAllocations().SingleAsync(g => g.OrderId == orderId);
        using (var released = await Post(path, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Release", ["Input.Reason"] = "Changed requirement",
            ["Input.Releases[0].GrantId"] = grant.Id.ToString(), ["Input.Releases[0].Quantity"] = "4"
        })) await AssertRedirect(released);
        Assert.That(await stock.Availability(itemId, binId), Is.EqualTo(new BinStockPosition(8, 0)));
        using (var quick = await Post(path, Select("AllocateAndShip", 1))) await AssertRedirect(quick);
        Assert.That(await stock.OnHand(itemId, binId), Is.EqualTo(7));
        var apiPath = $"/api/wms/sales/orders/{orderId}/allocations";
        var apiCommand = Guid.NewGuid();
        var request = new { commandId = apiCommand, lines = new[] { new { orderLineId = Guid.Parse(lineId), binId, quantity = 1m } } };
        using (var missingToken = await client.PostAsJsonAsync(apiPath, request))
            Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using var allocated = await client.PostAsJsonAsync(apiPath, request);
            Assert.That(allocated.StatusCode, Is.EqualTo(HttpStatusCode.OK), await allocated.Content.ReadAsStringAsync());
            using var replay = await client.PostAsJsonAsync(apiPath, request);
            Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var output = JsonDocument.Parse(await allocated.Content.ReadAsStringAsync());
            var grantId = output.RootElement.GetProperty("data")[0].GetProperty("id").GetGuid();
            using var release = await client.PostAsJsonAsync(apiPath + "/release",
                new { commandId = Guid.NewGuid(), reason = "API release", releases = new[] { new { grantId, quantity = 1m } } });
            Assert.That(release.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var position = await client.GetFromJsonAsync<JsonDocument>($"/api/wms/stock/on-hand?itemId={itemId}&binId={binId}");
            Assert.That(position!.RootElement.GetProperty("data").GetProperty("allocated").GetDecimal(), Is.Zero);
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>(); services.AddSingleton<IOperationAuthorizer>(new WarehouseAccess("ReadStock"));
        }));
        using var denied = deniedFactory.CreateClient();
        using var refusal = await denied.GetAsync(path);
        Assert.That(refusal.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test, Category("WarehouseWeb")]
    public async Task Warehouse_receiving_page_splits_bins_without_duplicating_accrual()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var vendorPath = await Master("vendors", "WV" + suffix, "Warehouse vendor");
        await Master("items", "RI" + suffix, "Receiving item");
        var facilityPath = await Master("warehouses", "RL" + suffix, "Receiving facility");
        var warehouseId = WarehousePathId(facilityPath);
        await WarehouseNetTerms(WarehousePathId(vendorPath), true, suffix);
        await Supplier("WV" + suffix, "RI" + suffix, "5");
        await using var warehouses = new WarehouseDbContext(ModuleContexts.Options<WarehouseDbContext>("warehouse", connectionString));
        var facility = await warehouses.Warehouses.Include(w => w.Bins).SingleAsync(w => w.Id == warehouseId);
        var second = facility.AddBin("SECOND", "Second storage bin"); await warehouses.SaveChangesAsync();
        var purchase = await Create("/procure-to-pay/orders/new", new() { ["Input.PartnerNumber"] = "WV" + suffix, ["Input.Date"] = "2026-01-15" });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = "RI" + suffix, ["Input.Quantity"] = "10", ["Input.Price"] = "5" });
        await OrderAction(purchase, "Submit");
        await OrderAction(purchase, "Schedule", new() { ["Input.WarehouseCode"] = "RL" + suffix });
        var orderId = WarehousePathId(purchase);
        var path = "/warehouse/purchase-orders/" + orderId;
        var html = await Get(path);
        Assert.That(html, Does.Contain("DEFAULT").And.Contain("SECOND").And.Contain("Receipt accounting date"));
        var lineId = Hidden(html, "Input.Selections[0].LineId");
        var values = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Date"] = "2026-01-15",
            ["Input.Selections[0].LineId"] = lineId, ["Input.Selections[0].BinId"] = facility.DefaultBinId.ToString(), ["Input.Selections[0].Quantity"] = "3",
            ["Input.Selections[1].LineId"] = lineId, ["Input.Selections[1].BinId"] = second.Id.ToString(), ["Input.Selections[1].Quantity"] = "7"
        };
        using (var receipt = await Post(path, values)) await AssertRedirect(receipt);
        using (var replay = await Post(path, values)) await AssertRedirect(replay);
        await using var db = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
        var stored = await db.Receipts.Include(r => r.Lines).ThenInclude(l => l.Bins).SingleAsync(r => r.PurchaseOrderId == orderId);
        Assert.That(stored.Total, Is.EqualTo(50));
        Assert.That(stored.Lines.Single().Bins.Count, Is.EqualTo(2));
        Assert.That(await Get(purchase), Does.Contain("SECOND").And.Contain(stored.Lines.Single().Bins.First().StockMovementId.ToString()));
    }
}
