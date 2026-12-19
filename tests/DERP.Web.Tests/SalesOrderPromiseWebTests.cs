using System.Text.RegularExpressions;
using DERP.Migrations;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Draft_sales_line_estimates_use_available_stock_then_preferred_vendor_lead_time()
    {
        await Master("customers", "PROMISE-C", "Promise customer");
        await Master("vendors", "PROMISE-P", "Preferred vendor");
        await Master("vendors", "PROMISE-A", "Alternate vendor");
        var stocked = WarehousePathId(await Master("items", "PROMISE-I", "Stocked item"));
        var unsourced = WarehousePathId(await Master("items", "PROMISE-N", "Unsourced item"));
        var warehouseId = WarehousePathId(await Master("warehouses", "PROMISE-W", "Promise warehouse"));
        await using var warehouse = new WarehouseDbContext(ModuleContexts.Options<WarehouseDbContext>("warehouse", connectionString));
        var bin = await warehouse.Warehouses.Where(w => w.Id == warehouseId).Select(w => w.DefaultBinId).SingleAsync();
        var clock = factory.Services.GetRequiredService<TimeProvider>();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        await using var source = NpgsqlDataSource.Create(connectionString);
        var actor = new WarehouseActor();
        var stock = new StockOperations(source, actor, clock, new WarehouseAccess(),
            eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(actor));
        await stock.Receive(Guid.NewGuid(), stocked, bin, 3, today, "Opening promise stock");

        async Task SetSupplier(string vendor, string days, bool preferred)
        {
            using var response = await Post("/procure-to-pay/supplier-items", new()
            {
                ["Input.ItemNumber"] = "PROMISE-I", ["Input.VendorNumber"] = vendor,
                ["Input.UnitPrice"] = "5", ["Input.VendorItemNumber"] = "V-PROMISE-I",
                ["Input.LeadTimeDays"] = days, ["Input.IsPreferred"] = preferred ? "true" : "false"
            });
            await AssertRedirect(response);
        }
        await SetSupplier("PROMISE-A", "2", preferred: false);
        await SetSupplier("PROMISE-P", "7", preferred: true);

        var path = await Create("/sales/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PROMISE-C", ["Input.Date"] = today.ToString("yyyy-MM-dd")
        });
        foreach (var item in new[] { stocked, stocked, unsourced })
        {
            var html = await Get(path);
            using var saved = await Post(path + "?handler=AddLine", new()
            {
                ["Line.CommandId"] = Hidden(html, "Line.CommandId"), ["Line.ItemId"] = item.ToString(), ["Line.Quantity"] = "2"
            });
            await AssertRedirect(saved);
        }
        var document = await Get(path);
        var rows = Regex.Matches(document, "<tr>\\s*<td>[123]</td>[\\s\\S]*?</tr>").Select(m => m.Value).ToArray();
        Assert.That(rows, Has.Length.EqualTo(3));
        Assert.That(rows[0], Does.Contain($"<time datetime=\"{today:yyyy-MM-dd}\">").And.Contain("Today (in stock)"));
        Assert.That(rows[1], Does.Contain($"<time datetime=\"{today.AddDays(7):yyyy-MM-dd}\">").And.Match(@"7\s+days vendor lead time"));
        Assert.That(rows[2], Does.Contain("No estimate").And.Not.Contain("<time"));
    }
}
