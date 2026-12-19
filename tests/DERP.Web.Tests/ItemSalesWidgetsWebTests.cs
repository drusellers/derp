using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Migrations;
using DERP.Purchasing;
using DERP.UserInterfaceManagement;
using DERP.Web.Widgets.MasterRecords;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class ItemWidgetDenial(string verb, Guid id) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(operation != verb || resourceId != id);
    }

    [Test]
    public async Task Item_sales_widgets_show_minimal_open_lines_and_handle_denial_independently()
    {
        var item = WarehousePathId(await Master("items", "WIDGET-ITEM", "Sales widget item"));
        var empty = WarehousePathId(await Master("items", "WIDGET-EMPTY", "Empty widget item"));
        var vendor = WarehousePathId(await Master("vendors", "WIDGET-VENDOR", "Sales widget vendor"));
        var path = $"/master-data/items/{item}";
        var purchase = new PurchaseOrder(vendor, new DateOnly(2026, 1, 15));
        purchase.AddLine(item, 11, 456.7891m);
        purchase.Submit(true);
        purchase.Approve();
        await using (var db = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString)))
        {
            db.Add(purchase); await db.SaveChangesAsync();
        }
        var layout = Guid.NewGuid();
        await SaveLayout(layout, new SaveScreenLayout(ItemScreens.Detail, "Item Sales", false, null,
            [LayoutPlacement(ItemDetailsWidget.Definition.Key), LayoutPlacement(ItemAvailabilityWidget.Definition.Key, 10), LayoutPlacement(ItemOpenPurchaseOrdersWidget.Definition.Key, 20)]));
        using (var binding = await client.PutAsJsonAsync(RoleLayoutPath("sales", ItemScreens.Detail), new SaveRoleLayoutOverride(layout, null)))
            Assert.That(binding.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await using var host = RoleTraceHost(); using var browser = RoleBrowser(host);
        var html = await browser.GetStringAsync(path);
        Assert.That(html, Does.Contain("Availability by active warehouse").Or.Contain("No active warehouses"));
        Assert.That(html, Does.Contain("<dt>ATP now</dt><dd>0</dd>"));
        Assert.That(html, Does.Contain(purchase.Number).And.Contain("Not scheduled").And.Not.Contain("456.7891"));
        Assert.That(html, Does.Not.Contain($"/purchasing/orders/{purchase.Id}"));
        Assert.That(await browser.GetStringAsync($"/master-data/items/{empty}"), Does.Contain("No open purchase orders for this item."));

        await using var denyPo = RoleTraceHost(s =>
        {
            s.RemoveAll<IOperationAuthorizer>();
            s.AddSingleton<IOperationAuthorizer>(new ItemWidgetDenial("ReadPurchaseOrder", purchase.Id));
        });
        using var withoutPo = RoleBrowser(denyPo);
        Assert.That(await withoutPo.GetStringAsync(path), Does.Contain("Incoming purchase orders are unavailable.")
            .And.Contain("<dt>ATP now</dt><dd>0</dd>").And.Not.Contain(purchase.Number));

        await using var denyStock = RoleTraceHost(s =>
        {
            s.RemoveAll<IOperationAuthorizer>();
            s.AddSingleton<IOperationAuthorizer>(new ItemWidgetDenial("ReadStock", item));
        });
        using var withoutStock = RoleBrowser(denyStock);
        Assert.That(await withoutStock.GetStringAsync(path), Does.Contain("Availability is unavailable.")
            .And.Not.Contain("<dt>ATP now</dt>").And.Contain(purchase.Number));

        var eventLink = Regex.Match(html, "href=\"([^\"]+)\"[^>]*>Event history</a>").Groups[1].Value;
        Assert.That(eventLink, Is.Not.Empty);
        Assert.That(await browser.GetStringAsync(WebUtility.HtmlDecode(eventLink)), Does.Contain("events.entity-history").And.Not.Contain("planning.item-availability"));
        await SelectWorkRole(browser, "accounting");
        Assert.That(await browser.GetStringAsync(path), Does.Contain("inventory.item-details")
            .And.Not.Contain("planning.item-availability").And.Not.Contain("purchasing.item-open-purchase-orders"));
        using var missing = await browser.GetAsync($"/master-data/items/{Guid.NewGuid()}");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
