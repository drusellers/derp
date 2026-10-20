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
        var locationPath = await Master("locations", "PROP-L", "Proposal location");
        var vendorPath = await Master("vendors", "PROP-V", "Proposal vendor");
        await Master("customers", "PROP-C", "Proposal customer");
        Guid Id(string path) => Guid.Parse(Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var itemId = Id(itemPath); var locationId = Id(locationPath); var vendorId = Id(vendorPath);
        using (var supplier = await Post("/procure-to-pay/supplier-items", new()
        { ["ItemNumber"] = "PROP-I", ["Input.VendorNumber"] = "PROP-V", ["Input.LeadTimeDays"] = "2" })) await AssertRedirect(supplier);
        var sale = await Create("/order-to-cash/orders/new", new() { ["Input.PartnerNumber"] = "PROP-C", ["Input.Date"] = "2026-01-15" });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "PROP-I", ["Input.Quantity"] = "8", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.LocationCode"] = "PROP-L" });
        const string root = "/planning/proposals";
        const string workspace = root + "?ItemNumber=PROP-I&LocationCode=PROP-L&PlanningDate=2026-01-15";
        var html = await Get(workspace);
        Assert.That(html, Does.Contain("Uncovered after pending"));
        var fields = new Dictionary<string, string> { ["ItemNumber"] = "PROP-I", ["LocationCode"] = "PROP-L",
            ["PlanningDate"] = "2026-01-15", ["RefreshCommandId"] = Hidden(html, "RefreshCommandId") };
        using (var preview = await Post(workspace + "&handler=PreviewRefresh", fields))
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("RefreshPurchaseProposals: refreshed"));
        using (var refreshed = await Post(workspace + "&handler=Refresh", fields)) await AssertRedirect(refreshed);
        html = await Get(workspace);
        var proposalId = Guid.Parse(Hidden(html, "Rows[0].ProposalId"));
        var version = Guid.Parse(Hidden(html, "Rows[0].Version"));
        Assert.That(await Get(root + "/" + proposalId), Does.Contain("SO demand coverage"));
        var request = new ProposalConversion(Guid.NewGuid(), itemId, locationId, new(2026, 1, 15), vendorId, new(2026, 1, 15),
            [new(proposalId, version, 3, 1.25m)]);
        const string api = "/api/planning/proposals";
        using (var noToken = await client.PostAsJsonAsync(api + "/convert", request)) Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var missingCost = await client.PostAsJsonAsync(api + "/convert", new
            {
                request.CommandId, request.ItemId, request.LocationId, request.PlanningDate, request.VendorId, request.OrderDate,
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
        html = await Get(workspace);
        var conversion = new Dictionary<string, string> { ["ItemNumber"] = "PROP-I", ["LocationCode"] = "PROP-L", ["PlanningDate"] = "2026-01-15",
            ["ConvertCommandId"] = Hidden(html, "ConvertCommandId"), ["VendorNumber"] = "PROP-V", ["OrderDate"] = "2026-01-15",
            ["Rows[0].Selected"] = "true", ["Rows[0].ProposalId"] = proposalId.ToString(), ["Rows[0].Version"] = Hidden(html, "Rows[0].Version"),
            ["Rows[0].Quantity"] = "5" };
        using (var missingCost = await Post(workspace + "&handler=Convert", conversion))
            Assert.That(await missingCost.Content.ReadAsStringAsync(), Does.Contain("Enter an agreed unit cost"));
        conversion["Rows[0].UnitCost"] = "2";
        using (var preview = await Post(workspace + "&handler=PreviewConvert", conversion))
            Assert.That(await preview.Content.ReadAsStringAsync(), Does.Contain("ConvertPurchaseProposals: converted"));
        using (var saved = await Post(workspace + "&handler=Convert", conversion)) await AssertRedirect(saved);
        await using var db = new PlanningDbContext(ModuleContexts.Options<PlanningDbContext>("planning", connectionString));
        Assert.That(await db.Allocations.Where(a => a.ProposalId == proposalId).SumAsync(a => a.Quantity), Is.EqualTo(8));
    }
}
