using System.Net;
using System.Text.Json;
using System.Net.Http.Json;
using DERP.Migrations;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Inventory_workspace_pivots_previews_and_retries_same_child_manifest()
    {
        await Master("items","INV-I","Inventory item");
        await Master("warehouses","INV-L","Inventory warehouse");
        await Master("vendors","INV-V","Inventory supplier");
        await Master("customers","INV-C","Inventory customer");
        using (var supplier=await Post("/procure-to-pay/supplier-items",new()
            { ["Input.ItemNumber"]="INV-I",["Input.VendorNumber"]="INV-V",["Input.LeadTimeDays"]="0",
              ["Input.UnitPrice"]="2",["Input.VendorItemNumber"]="SUP-INV" })) await AssertRedirect(supplier);
        var sale=await Create("/order-to-cash/orders/new",new() { ["Input.PartnerNumber"]="INV-C",["Input.Date"]="2026-01-15" });
        await OrderAction(sale,"AddLine",new() { ["Input.ItemNumber"]="INV-I",["Input.Quantity"]="8",["Input.Price"]="10" });
        await OrderAction(sale,"Submit");
        var unscheduled=await Get("/planning/shortages?ItemNumber=INV-I&PlanningDate=2026-01-15");
        Assert.That(unscheduled,Does.Contain("Unassigned planning inputs").And.Contain("INV-I").And.Contain("No matching inventory pairs"));
        await OrderAction(sale,"Schedule",new() { ["Input.WarehouseCode"]="INV-L" });
        const string page="/inventory?ItemNumber=INV-I&PlanningDate=2026-01-15";
        var html=await Get(page);
        Assert.That(html,Does.Contain("Physical shortage").And.Contain("Buying need").And.Contain("All warehouses").And.Contain("All items"));
        var fields=new Dictionary<string,string> { ["ItemNumber"]="INV-I",["PlanningDate"]="2026-01-15",["Selections[0].Selected"]="true" };
        foreach (var field in new[] { "CommandId","ItemId","WarehouseId","PlanningDate" }) fields["Selections[0]."+field]=Hidden(html,"Selections[0]."+field);
        using (var preview=await Post(page+"&handler=PreviewRefresh",fields))
        {
            var body=await preview.Content.ReadAsStringAsync();
            Assert.That(body,Does.Contain("Confirm selected refreshes").And.Contain("refreshed"));
            Assert.That(Hidden(body,"Selections[0].CommandId"),Is.EqualTo(fields["Selections[0].CommandId"]));
        }
        await using var db=new PlanningDbContext(ModuleContexts.Options<PlanningDbContext>("planning",connectionString));
        Assert.That(await db.Operations.CountAsync(),Is.Zero);
        for (var retry=0;retry<2;retry++)
        {
            using var response=await Post(page+"&handler=Refresh",fields);
            Assert.That(response.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            var body=await response.Content.ReadAsStringAsync();
            Assert.That(body,Does.Contain("Review recommendation").And.Contain("Retry original manifest"));
        }
        Assert.That(await db.Operations.CountAsync(),Is.EqualTo(1));
        using var api=await client.GetAsync("/api/ims/planning/inventory?planningDate=2026-01-15");
        Assert.That(api.Headers.CacheControl?.NoStore,Is.True);
        using var json=JsonDocument.Parse(await api.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.GetProperty("data").GetProperty("rows").GetArrayLength(),Is.EqualTo(1));
        Assert.That(await Get("/planning/shortages?ItemNumber=INV-I&WarehouseCode=INV-L&PlanningDate=2026-01-15"),Does.Contain("Time-phased demand and coverage"));
        var manifest=new[] { new ProposalRefresh(Guid.NewGuid(),Guid.Parse(fields["Selections[0].ItemId"]),Guid.Parse(fields["Selections[0].WarehouseId"]),new(2026,1,15)) };
        using (var tokens=await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN",tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var preview=await client.PostAsJsonAsync("/api/ims/planning/proposals/refresh/bulk/preview",manifest))
            {
                Assert.That(preview.StatusCode,Is.EqualTo(HttpStatusCode.OK));
                Assert.That(await preview.Content.ReadAsStringAsync(),Does.Contain("refreshed"));
            }
            for (var retry=0;retry<2;retry++)
            {
                using var refreshed=await client.PostAsJsonAsync("/api/ims/planning/proposals/refresh/bulk",manifest);
                Assert.That(refreshed.StatusCode,Is.EqualTo(HttpStatusCode.OK));
            }
            Assert.That(await db.Operations.CountAsync(),Is.EqualTo(2));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }
}
