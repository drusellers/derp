using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.EDI;
using DERP.EdiIntegration;
using DERP.Migrations;
using DERP.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private static Dictionary<string, string> EdiValues(string html, Guid vendorId) => new()
    {
        ["Input.NewId"] = Hidden(html, "Input.NewId"), ["Input.Version"] = Hidden(html, "Input.Version"),
        ["VendorId"] = vendorId.ToString(), ["Role"] = "Vendor",
        ["Input.Code"] = "EDI-" + Guid.NewGuid().ToString("N")[..10], ["Input.Name"] = "Acme <script>", ["Input.IsActive"] = "true",
        ["Input.LocalQualifier"] = "ZZ", ["Input.LocalInterchangeId"] = "DERP", ["Input.LocalApplicationId"] = "DERP",
        ["Input.RemoteQualifier"] = "ZZ", ["Input.RemoteInterchangeId"] = "ACME", ["Input.RemoteApplicationId"] = "ACME",
        ["Input.InterchangeVersion"] = "00501", ["Input.GroupVersion"] = "005010", ["Input.UsageIndicator"] = "P",
        ["Input.TransactionSets"] = "850, 855, 850"
    };

    private static void AssertEdiLearningLinks(string html)
    {
        foreach (var anchor in new[] { "purpose", "business-relationship", "profile-labels", "identifiers", "envelope-agreement", "next-steps" })
            Assert.That(html, Does.Contain($"href=\"/edi/learn/trading-partners#{anchor}\""));
        var links = Regex.Matches(html, "<a[^>]*href=\"/edi/learn/trading-partners#[^\"]+\"[^>]*>");
        Assert.That(links.Count, Is.EqualTo(6));
        foreach (Match link in links)
            Assert.That(link.Value, Does.Contain("target=\"_blank\"").And.Contain("rel=\"noopener\""));
        foreach (var field in new[] { "vendor", "partner-code", "partner-name" })
            Assert.That(html, Does.Contain($"aria-describedby=\"{field}-help\"").Or.Contain("This relationship cannot be reassigned"));
    }

    [Test]
    public async Task Edi_vendor_enrollment_preview_export_staleness_and_deactivation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var vendorPath = await Master("vendors", "EDI-V-" + suffix, "EDI vendor");
        var vendorId = Guid.Parse(Regex.Match(vendorPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var itemPath = await Master("items", "EDI-I-" + suffix, "EDI item");
        var itemId = Guid.Parse(Regex.Match(itemPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        Guid orderId; Guid orderVersion;
        await using (var db = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString)))
        {
            var order = new PurchaseOrder(vendorId, new DateOnly(2026, 1, 15));
            order.AddLine(itemId, 2.3456m, 10.1234m, "ACME-PART");
            db.Add(order); await db.SaveChangesAsync();
            orderId = order.Id; orderVersion = order.Version;
        }
        var orderPath = "/procure-to-pay/orders/" + orderId;
        var orderHtml = await Get(orderPath);
        Assert.That(orderHtml, Does.Contain("Set up this vendor as an EDI trading partner").And.Not.Contain(">View X12 doc<"));
        var enrollmentPath = $"/edi/partners/edit?vendorId={vendorId}&OrderId={orderId}";
        var html = await Get(enrollmentPath);
        Assert.That(html, Does.Contain(("EDI-V-" + suffix).ToUpperInvariant()));
        AssertEdiLearningLinks(html);
        var values = EdiValues(html, vendorId);
        values["OrderId"] = orderId.ToString();
        values["Input.TransactionSets"] = "TA1";
        using (var invalid = await Post(enrollmentPath, values))
            Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("three-digit"));
        values["Input.TransactionSets"] = "850, 855, 850";
        using (var saved = await Post(enrollmentPath, values))
            Assert.That(await AssertRedirect(saved), Is.EqualTo(orderPath + "#order-workspace"));
        await using var edi = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        var row = await edi.Partners.AsNoTracking().SingleAsync(x => x.VendorId == vendorId);
        var editPath = "/edi/partners/edit/" + row.Id;
        var edit = await Get(editPath);
        Assert.That(edit, Does.Contain("Acme &lt;script&gt;").And.Contain("Relationship type: Vendor"));
        AssertEdiLearningLinks(edit);
        Assert.That(await Get(vendorPath), Does.Contain(row.Code));
        using (var export = await client.GetAsync(editPath + "?handler=Export"))
        {
            Assert.That(export.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var json = await export.Content.ReadAsStringAsync();
            var p = JsonSerializer.Deserialize<TradingPartner>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.DoesNotThrow(p.Validate);
            Assert.That(p.TransactionSets, Is.EqualTo(new[] { "850", "855" }));
            Assert.That(json, Does.Not.Contain("vendorId"));
        }
        Assert.That(await Get(orderPath), Does.Contain(">View X12 doc<"));
        var previewPath = $"/edi/purchase-orders/{orderId}/x12";
        var previewHtml = await Get(previewPath);
        Assert.That(previewHtml, Does.Contain("Preview only — do not send.").And.Contain("Draft").And.Contain("PO1*1*2.3456*EA*10.1234**VP*ACME-PART"));
        var downloadPath = WebUtility.HtmlDecode(Regex.Match(previewHtml, "<a href=\"([^\"]*download=true[^\"]*)\"").Groups[1].Value);
        Assert.That(downloadPath, Is.Not.Empty);
        using (var download = await client.GetAsync(downloadPath))
        {
            Assert.That(download.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var x12 = await download.Content.ReadAsStringAsync();
            Assert.DoesNotThrow(() => (row.Profile() with { UsageIndicator = "T" }).Validate(X12Codec.Read(x12), EdiDirection.Outbound));
        }
        using (var changedDownload = await client.GetAsync(downloadPath.Replace("fingerprint=", "fingerprint=stale-")))
            Assert.That(changedDownload.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using (var db = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString)))
            Assert.That((await db.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == orderId)).Version, Is.EqualTo(orderVersion));
        Assert.That((await edi.Partners.AsNoTracking().SingleAsync(x => x.Id == row.Id)).Version, Is.EqualTo(row.Version));

        values["Input.Version"] = row.Version.ToString();
        values["Input.IsActive"] = "false";
        values.Remove("OrderId");
        using (var deactivate = await Post(editPath, values)) await AssertRedirect(deactivate);
        AssertEdiLearningLinks(await Get(editPath));
        using (var stale = await Post(editPath, values)) Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using (var export = await client.GetAsync(editPath + "?handler=Export")) Assert.That(export.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Get(previewPath), Does.Contain("Activate the saved partner profile").And.Not.Contain("Download test preview"));
        using (var direct = await client.GetAsync(previewPath + "?download=true")) Assert.That(direct.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        values.Remove("__RequestVerificationToken");
        using (var noToken = await client.PostAsync(editPath, new FormUrlEncodedContent(values))) Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var missing = await client.GetAsync("/edi/partners/edit/" + Guid.NewGuid())) Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using (var missing = await client.GetAsync("/edi/purchase-orders/" + Guid.NewGuid() + "/x12")) Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("Draft")]
    [TestCase("Rejected")]
    [TestCase("Accepted")]
    [TestCase("Cancelled")]
    [TestCase("Closed")]
    public async Task Edi_preview_labels_every_order_lifecycle_without_changing_it(string state)
    {
        var vendorPath = await Master("vendors", "EDI-STATE-" + Guid.NewGuid().ToString("N")[..8], "Lifecycle vendor");
        var vendorId = Guid.Parse(Regex.Match(vendorPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var itemPath = await Master("items", "EDI-STATE-" + Guid.NewGuid().ToString("N")[..8], "Lifecycle item");
        var itemId = Guid.Parse(Regex.Match(itemPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var order = new PurchaseOrder(vendorId, new DateOnly(2026, 1, 15));
        order.AddLine(itemId, 1, 0);
        if (state == "Rejected") { order.Submit(true); order.ReturnForChanges(); }
        if (state is "Accepted" or "Closed") { order.Submit(true); order.Approve(); }
        if (state == "Cancelled") order.Cancel();
        if (state == "Closed") order.Close();
        await using (var db = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString)))
        { db.Add(order); await db.SaveChangesAsync(); }
        var values = EdiValues(await Get("/edi/partners/edit"), vendorId);
        using (var saved = await Post("/edi/partners/edit", values)) await AssertRedirect(saved);
        var path = $"/edi/purchase-orders/{order.Id}/x12";
        Assert.That(await Get(path), Does.Contain("<strong>" + state + "</strong>").And.Contain("PO1*1*1*EA*0~"));
        await using var check = new PurchasingDbContext(ModuleContexts.Options<PurchasingDbContext>("purchasing", connectionString));
        var stored = await check.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        Assert.That(stored.Version, Is.EqualTo(order.Version));
        Assert.That(stored.Status.ToString(), Is.EqualTo(state));
    }

    [Test]
    public async Task Edi_import_requires_confirmation_preserves_files_and_assigns_a_vendor()
    {
        var directory = Path.Combine(Path.GetTempPath(), "derp-web-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var profile = new TradingPartner
            {
                Id = Guid.NewGuid(), Code = "LOCAL-" + Guid.NewGuid().ToString("N")[..8], Name = "Legacy vendor",
                Local = new() { InterchangeId = "DERP", ApplicationId = "DERP" },
                Remote = new() { InterchangeId = "ACME", ApplicationId = "ACME" }, TransactionSets = ["850"]
            };
            var source = new TradingPartnerEnrollment(profile, Guid.NewGuid(), true, DateTimeOffset.UtcNow, "legacy-actor");
            var path = Path.Combine(directory, "partners.json");
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new[] { source }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await File.WriteAllBytesAsync(path, bytes);
            await using var localFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.RemoveAll<LegacyCatalog>(services);
                Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, new LegacyCatalog(directory));
            }));
            using var local = localFactory.CreateClient(new() { AllowAutoRedirect = false });
            var html = await local.GetStringAsync("/edi/partners/import");
            await using var db = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
            Assert.That(await db.Partners.AnyAsync(x => x.Id == profile.Id), Is.False); // GET cannot import
            var values = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken"),
                ["Fingerprint"] = Hidden(html, "Fingerprint")
            };
            await File.WriteAllTextAsync(path, "[]");
            using (var changed = await local.PostAsync("/edi/partners/import", new FormUrlEncodedContent(values)))
                Assert.That(await changed.Content.ReadAsStringAsync(), Does.Contain("catalog changed"));
            await File.WriteAllBytesAsync(path, bytes);
            using (var confirmed = await local.PostAsync("/edi/partners/import", new FormUrlEncodedContent(values)))
                Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            var row = await db.Partners.AsNoTracking().SingleAsync(x => x.Id == profile.Id);
            Assert.That(row.Role, Is.EqualTo("Unlinked"));
            Assert.That(await File.ReadAllBytesAsync(path), Is.EqualTo(bytes));
            var vendorPath = await Master("vendors", "IMPORTED-" + Guid.NewGuid().ToString("N")[..8], "Assigned vendor");
            var vendorId = Guid.Parse(Regex.Match(vendorPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
            var editPath = "/edi/partners/edit/" + profile.Id;
            var importedEdit = await Get(editPath);
            AssertEdiLearningLinks(importedEdit);
            var editValues = EdiValues(importedEdit, vendorId);
            editValues["Input.Code"] = profile.Code;
            using (var assigned = await Post(editPath, editValues)) await AssertRedirect(assigned);
            Assert.That((await db.Partners.AsNoTracking().SingleAsync(x => x.Id == profile.Id)).VendorId, Is.EqualTo(vendorId));
            values.Remove("__RequestVerificationToken");
            using (var noToken = await local.PostAsync("/edi/partners/import", new FormUrlEncodedContent(values)))
                Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public async Task Edi_navigation_groups_setup_partners_and_document_support()
    {
        var html = await Get("/edi");
        Assert.That(html, Does.Contain("EDI Management").And.Contain("/edi/inbox").And.Contain("/edi/receive")
            .And.Contain("Receiving a document never approves an order"));
        Assert.That(await Get("/documentation/edi/x12-document-support"), Does.Contain("limited outbound purchase-order 850 demo").And.Contain("TA1"));
    }
}
