using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task Order_approval_API_requires_antiforgery_exact_submission_and_replays_success(bool purchase)
    {
        var area = purchase ? "purchasing" : "sales";
        await Master(purchase ? "vendors" : "customers", "DOC-API-P", "API approval party");
        await Master("items", "DOC-API-I", "API approval item");
        if (purchase) await Supplier("DOC-API-P", "DOC-API-I", "7");
        var document = await Create($"/{area}/orders/new", new()
        {
            ["Input.PartnerNumber"] = "DOC-API-P", ["Input.Date"] = "2026-01-15"
        });
        var id = Guid.Parse(document.Split('/').Last());
        var subsystem = purchase ? "pms" : "oms";
        var api = $"/api/{subsystem}/{area}/orders/{id}";
        using (var denied = await client.PostAsJsonAsync(api + "/submit", new { commandId = Guid.NewGuid(), expectedVersion = Guid.NewGuid() }))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var token = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            await using var inventory = new DERP.Inventory.InventoryDbContext(ModuleContexts.Options<DERP.Inventory.InventoryDbContext>("inventory", connectionString));
            var itemId = await inventory.Items.Where(i => i.Number == "DOC-API-I").Select(i => i.Id).SingleAsync();
            var version = Guid.Parse(Hidden(await Get(document), "Input.ExpectedVersion"));
            using (var saved = await client.PutAsJsonAsync(api + "/draft", new
            {
                commandId = Guid.NewGuid(), expectedVersion = version, date = "2026-01-15",
                lines = new[] { new { itemId, quantity = 2, price = 7 } }
            }))
                Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            version = Guid.Parse(Hidden(await Get(document), "Input.ExpectedVersion"));
            using var submitted = await client.PostAsJsonAsync(api + "/submit", new { commandId = Guid.NewGuid(), expectedVersion = version });
            Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.OK), await submitted.Content.ReadAsStringAsync());
            using var payload = JsonDocument.Parse(await submitted.Content.ReadAsStringAsync());
            var data = payload.RootElement.GetProperty("data");
            Assert.That(data.GetProperty("outcome").GetString(), Is.EqualTo("submitted"));
            var expectedVersion = data.GetProperty("orderVersion").GetGuid();
            var submissionId = data.GetProperty("id").GetGuid();
            using (var forged = await client.PostAsJsonAsync(api + "/approve", new { commandId = Guid.NewGuid(), expectedVersion, submissionId = Guid.NewGuid() }))
                Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var commandId = Guid.NewGuid();
            for (var retry = 0; retry < 2; retry++)
            {
                using var approved = await client.PostAsJsonAsync(api + "/approve", new { commandId, expectedVersion, submissionId });
                Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await approved.Content.ReadAsStringAsync());
            }
            Assert.That(await Get(document), Does.Contain("Accepted"));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Dedicated_order_documents_edit_submit_and_review_the_same_process_record(bool purchase)
    {
        var area = purchase ? "purchasing" : "sales";
        var flow = purchase ? "procure-to-pay" : "order-to-cash";
        await Master(purchase ? "vendors" : "customers", "DOC-P", "Document party");
        await Master("items", "DOC-I", "Document item");
        if (purchase) await Supplier("DOC-P", "DOC-I", "7");
        var document = await Create($"/{area}/orders/new", new()
        {
            ["Input.PartnerNumber"] = "DOC-P", ["Input.Date"] = "2026-01-15"
        });
        Assert.That(document, Does.StartWith($"/{area}/orders/"));
        var id = Guid.Parse(document.Split('/').Last());
        var editor = await Get(document + "/edit");
        using (var saved = await Post(document + "/edit", new()
        {
            ["Input.CommandId"] = Hidden(editor, "Input.CommandId"),
            ["Input.ExpectedVersion"] = Hidden(editor, "Input.ExpectedVersion"),
            ["Input.Date"] = "2026-01-16", ["Input.CustomerReference"] = "DOC-PO",
            ["Input.Lines[0].ItemNumber"] = "DOC-I", ["Input.Lines[0].Quantity"] = "2", ["Input.Lines[0].Price"] = "7"
        }))
            Assert.That(await AssertRedirect(saved), Is.EqualTo(document));
        var html = await Get(document);
        Assert.That(html, Does.Contain("Document party").And.Contain("Document item").And.Contain("14.00"));
        if (!purchase)
            Assert.That(html, Does.Contain("$14.00").And.Contain("$7.0000").And.Contain("Subtotal: $14.00")
                .And.Contain("Freight: $0.00").And.Contain("Tax: $0.00"));
        var submitted = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.Action"] = "Submit"
        };
        using (var response = await Post(document, submitted)) await AssertRedirect(response);
        html = await Get(document);
        Assert.That(html, Does.Contain("Pending approval").And.Contain("Review order approval"));
        Assert.That(await Get($"/{area}/orders/approvals"), Does.Contain(document));
        Assert.That(await Get($"/{area}/orders?Search=DOC-P&From=2026-01-01&To=2026-02-01"), Does.Contain(document));
        var process = $"/{flow}/orders/{id}";
        var processHtml = await Get(process);
        Assert.That(processHtml, Does.Contain("Review order approval").And.Contain(document));
        var decision = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Approve",
            ["Input.ExpectedVersion"] = Hidden(html, "Input.ExpectedVersion"),
            ["Input.SubmissionId"] = Hidden(html, "Input.SubmissionId")
        };
        using (var response = await Post(document + "?process=true", decision))
            Assert.That(await AssertRedirect(response), Is.EqualTo(process));
        Assert.That(await Get(document), Does.Contain("Accepted").And.Not.Contain("Review order approval"));
        Assert.That(await Get($"/{area}/orders/approvals"), Does.Not.Contain($"href=\"{document}\""));
        decision["Input.CommandId"] = Guid.NewGuid().ToString();
        using (var stale = await Post(document, decision)) Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Order_document_editor_rejects_stale_save_and_retains_attempted_values(bool purchase)
    {
        var area = purchase ? "purchasing" : "sales";
        await Master(purchase ? "vendors" : "customers", "DOC-STALE", "Stale document party");
        var document = await Create($"/{area}/orders/new", new()
        {
            ["Input.PartnerNumber"] = "DOC-STALE", ["Input.Date"] = "2026-01-15"
        });
        var editor = await Get(document + "/edit");
        var fields = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.ExpectedVersion"] = Hidden(editor, "Input.ExpectedVersion"),
            ["Input.Date"] = "2026-01-16"
        };
        using (var first = await Post(document + "/edit", fields)) await AssertRedirect(first);
        fields["Input.CommandId"] = Guid.NewGuid().ToString(); fields["Input.Date"] = "2026-01-17";
        using var stale = await Post(document + "/edit", fields);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await stale.Content.ReadAsStringAsync(), Does.Contain("2026-01-17"));
    }
}
