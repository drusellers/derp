using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Migrations;
using DERP.Planning;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Purchase_proposal_workbench_and_API_share_versioned_retry_safe_buyer_workflow()
    {
        var itemPath = await Master("items", "PROP-I", "Proposal item");
        var locationPath = await Master("warehouses", "PROP-L", "Proposal warehouse");
        var vendorPath = await Master("vendors", "PROP-V", "Proposal vendor");
        await Master("customers", "PROP-C", "Proposal customer");
        Guid Id(string path) => Guid.Parse(Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var itemId = Id(itemPath); var locationId = Id(locationPath); var vendorId = Id(vendorPath);
        using (var supplier = await Post("/procure-to-pay/supplier-items", new()
        { ["Input.ItemNumber"] = "PROP-I", ["Input.VendorNumber"] = "PROP-V", ["Input.LeadTimeDays"] = "2",
            ["Input.UnitPrice"] = "3.25", ["Input.VendorItemNumber"] = "PROP-SKU", ["Input.IsPreferred"] = "true" })) await AssertRedirect(supplier);
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "PROP-C", ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "PROP-I", ["Input.Quantity"] = "8", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        const string root = "/planning/proposals";
        const string workspace = root + "?ItemNumber=PROP-I&WarehouseCode=PROP-L&PlanningDate=2026-01-15";
        var initial = await Get(root);
        Assert.That(initial, Does.Contain("Select an item").And.Contain("Select a warehouse").And.Contain("proposal-filters__fields"));
        Assert.That(initial, Does.Not.Contain("validation-summary-errors"));
        var incomplete = await Get(workspace);
        Assert.That(incomplete, Does.Contain("Sales demand needs a schedule").And.Contain("This plan is incomplete"));
        var salesLink = Regex.Match(incomplete, $"<a[^>]*href=\"{Regex.Escape(sale)}\"[^>]*>.*?</a>", RegexOptions.Singleline).Value;
        Assert.That(salesLink, Does.Contain("Sales order "));
        Assert.That(salesLink, Does.Not.Contain(Id(sale).ToString() + " <"));
        Assert.That(WebUtility.HtmlDecode(incomplete), Does.Contain($"href=\"/master-data/vendors/{vendorId}\"").And.Contain("PROP-V · Proposal vendor"));
        Assert.That(incomplete, Does.Not.Contain("Complete: False").And.Not.Contain("Eligible vendors (UUID"));
        await OrderAction(sale, "Schedule", new() { ["Input.WarehouseCode"] = "PROP-L" });
        var html = await Get(workspace);
        Assert.That(html, Does.Contain("Uncovered after pending").And.Contain("No buyer exceptions found.")
            .And.Contain("No missing or unavailable inputs found."));
        void AssertOptions(string page, string field, string value, string label)
        {
            var select = Regex.Match(page, $"<select\\b[^>]*name=\"{field}\"[^>]*>.*?</select>", RegexOptions.Singleline).Value;
            Assert.That(select, Does.Contain($"value=\"{value}\"").And.Contain(label));
            Assert.That(select, Does.Contain("selected=\"selected\""));
        }
        AssertOptions(html, "ItemNumber", "PROP-I", "Proposal item");
        AssertOptions(html, "WarehouseCode", "PROP-L", "Proposal warehouse");
        var fields = new Dictionary<string, string> { ["ItemNumber"] = "PROP-I", ["WarehouseCode"] = "PROP-L",
            ["PlanningDate"] = "2026-01-15", ["RefreshCommandId"] = Hidden(html, "RefreshCommandId") };
        using (var preview = await Post(workspace + "&handler=PreviewRefresh", fields))
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("Refresh purchase proposals").And.Contain("Predicted: Refreshed"));
        using (var refreshed = await Post(workspace + "&handler=Refresh", fields)) await AssertRedirect(refreshed);
        html = await Get(workspace);
        AssertOptions(html, "VendorNumber", "PROP-V", "Proposal vendor");
        Assert.That(html, Does.Contain("PROP-SKU").And.Contain("supplier-prices.js"));
        var proposalId = Guid.Parse(Hidden(html, "Rows[0].ProposalId"));
        var version = Guid.Parse(Hidden(html, "Rows[0].Version"));
        var proposalHtml = WebUtility.HtmlDecode(await Get(root + "/" + proposalId));
        Assert.That(proposalHtml, Does.Contain("Sales demand covered").And.Contain("PROP-I · Proposal item")
            .And.Contain("PROP-L · Proposal warehouse").And.Contain("Not converted")
            .And.Contain("No purchase orders created from this proposal yet.")
            .And.Contain("Operation history").And.Contain("Decision checks").And.Contain("version 1"));
        Assert.That(proposalHtml, Does.Not.Contain("v@result").And.Not.Contain("Superseded False"));
        Assert.That(proposalHtml, Does.Contain($"href=\"{sale}\"").And.Contain("Review purchase planning workspace"));
        var request = new ProposalConversion(Guid.NewGuid(), itemId, locationId, new(2026, 1, 15), vendorId, new(2026, 1, 15),
            [new(proposalId, version, 3, 1.25m)]);
        const string api = "/api/ims/planning/proposals";
        using (var noToken = await client.PostAsJsonAsync(api + "/convert", request)) Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var missingCost = await client.PostAsJsonAsync(api + "/convert", new
            {
                request.CommandId, request.ItemId, request.WarehouseId, request.PlanningDate, request.VendorId, request.OrderDate,
                Selections = new[] { new { ProposalId = proposalId, Version = version, Quantity = 3 } }
            })) Assert.That(missingCost.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using (var preview = await client.PostAsJsonAsync(api + "/refresh/preview", new ProposalRefresh(Guid.Empty, itemId, locationId, new(2026, 1, 15))))
                Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync());
            using (var preview = await client.PostAsJsonAsync(api + "/convert/preview", request))
            {
                Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync());
                Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("converted"));
            }
            for (var i = 0; i < 2; i++)
            {
                using var saved = await client.PostAsJsonAsync(api + "/convert", request);
                Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            }
            using (var stale = await client.PostAsJsonAsync(api + "/convert", request with { CommandId = Guid.NewGuid() }))
                Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var detail = await client.GetFromJsonAsync<JsonDocument>(api + "/" + proposalId);
            Assert.That(detail!.RootElement.GetProperty("data").GetProperty("allocations").GetArrayLength(), Is.EqualTo(1));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        var partialDetail = await Get(root + "/" + proposalId);
        Assert.That(partialDetail, Does.Contain("Partly converted").And.Contain("Create draft purchase order")
            .And.Contain("Purchase order ").And.Contain("/procure-to-pay/orders/"));
        html = await Get(workspace);
        var conversion = new Dictionary<string, string> { ["ItemNumber"] = "PROP-I", ["WarehouseCode"] = "PROP-L", ["PlanningDate"] = "2026-01-15",
            ["ConvertCommandId"] = Hidden(html, "ConvertCommandId"), ["VendorNumber"] = "PROP-V", ["OrderDate"] = "2026-01-15",
            ["Rows[0].Selected"] = "true", ["Rows[0].ProposalId"] = proposalId.ToString(), ["Rows[0].Version"] = Hidden(html, "Rows[0].Version"),
            ["Rows[0].Quantity"] = "5" };
        using (var missingCost = await Post(workspace + "&handler=Convert", conversion))
        {
            var failed = await missingCost.Content.ReadAsStringAsync();
            Assert.That(failed, Does.Contain("Enter an agreed unit cost"));
            AssertOptions(failed, "ItemNumber", "PROP-I", "Proposal item");
            AssertOptions(failed, "WarehouseCode", "PROP-L", "Proposal warehouse");
            AssertOptions(failed, "VendorNumber", "PROP-V", "Proposal vendor");
            Assert.That(Hidden(failed, "ConvertCommandId"), Is.EqualTo(conversion["ConvertCommandId"]));
        }
        conversion["Rows[0].UnitCost"] = "2";
        using (var preview = await Post(workspace + "&handler=PreviewConvert", conversion))
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("Convert purchase proposals").And.Contain("Predicted: Converted"));
        using (var saved = await Post(workspace + "&handler=Convert", conversion)) await AssertRedirect(saved);
        await using var db = new PlanningDbContext(ModuleContexts.Options<PlanningDbContext>("planning", connectionString));
        Assert.That(await db.Allocations.Where(a => a.ProposalId == proposalId).SumAsync(a => a.Quantity), Is.EqualTo(8));
        Assert.That(await Get(root + "/" + proposalId), Does.Contain("Fully converted")
            .And.Contain("All recommended quantity has been converted."));
    }
}
