using System.Net;
using System.Text;
using DERP.EDI;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private const string InboundSample =
        "ISA*00*          *00*          *ZZ*ACME           *ZZ*DERP           *261020*1200*^*00501*000000001*0*T*:~" +
        "GS*PO*ACME*DERP*20261020*1200*1*X*005010~ST*850*0001~BEG*00*SA*PO123**20261020~" +
        "PO1*1*2*EA*10.00**VP*PART1~CTT*1~SE*5*0001~GE*1*1~IEA*1*000000001~";

    private async Task<HttpResponseMessage> UploadEdi(string text, Guid? partnerId = null, bool token = true)
    {
        using var content = new MultipartFormDataContent();
        if (token) content.Add(new StringContent(Hidden(await Get("/edi/upload"), "__RequestVerificationToken")), "__RequestVerificationToken");
        if (partnerId is { } id) content.Add(new StringContent(id.ToString()), "PartnerId");
        content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "DocumentFile", "../../untrusted.x12");
        return await client.PostAsync("/edi/upload", content);
    }

    [Test]
    public async Task Edi_upload_viewer_checks_envelopes_escapes_values_and_requires_antiforgery()
    {
        using (var result = await UploadEdi(InboundSample))
        {
            var html = await result.Content.ReadAsStringAsync();
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("Generic X12 viewer").And.Contain("PO101").And.Contain("PART1"));
            Assert.That(html, Does.Not.Contain("Create draft sales order"));
            Assert.That(result.Headers.CacheControl?.NoStore, Is.True);
        }
        using (var malformed = await UploadEdi("not edi"))
            Assert.That(await malformed.Content.ReadAsStringAsync(), Does.Not.Contain("Canonical X12 text").And.Contain("validation-summary-errors"));
        using (var oversized = await UploadEdi(new string('x', 256_001)))
            Assert.That(await oversized.Content.ReadAsStringAsync(), Does.Contain("256 KB"));
        using (var missing = await UploadEdi(InboundSample, token: false))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var doc = X12Codec.Read(InboundSample);
        doc.Segments.Insert(4, new("N1", ["ST", "<script>alert(1)</script>"]));
        doc.Segments.Single(s => s.Tag == "SE").Elements[0] = "6";
        using var escaped = await UploadEdi(X12Codec.Write(doc));
        var escapedHtml = await escaped.Content.ReadAsStringAsync();
        Assert.That(escapedHtml, Does.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>"));
    }

    [Test]
    public async Task Customer_850_upload_reviews_creates_draft_replays_and_rejects_tampering()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customerPath = await Master("customers", "EDI-C-" + suffix, "EDI upload customer");
        var customerId = Guid.Parse(System.Text.RegularExpressions.Regex.Match(customerPath, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var itemNumber = ("EDI-I-" + suffix).ToUpperInvariant();
        await Master("items", itemNumber, "EDI upload item");
        var path = "/edi/partners/edit?customerId=" + customerId;
        var values = EdiValues(await Get(path), Guid.Empty);
        values["Role"] = "Customer";
        values["CustomerId"] = customerId.ToString();
        values["Input.UsageIndicator"] = "T";
        using var enrolled = await Post(path, values);
        var partnerPath = await AssertRedirect(enrolled);
        var partnerId = Guid.Parse(partnerPath.Split('/').Last());
        var source = InboundSample.Replace("PART1", itemNumber);
        using var upload = await UploadEdi(source, partnerId);
        var reviewHtml = await upload.Content.ReadAsStringAsync();
        Assert.That(reviewHtml, Does.Contain("Create draft sales order").And.Contain("EDI upload customer"));
        var review = Hidden(reviewHtml, "ReviewToken");
        using (var tampered = await Post("/edi/upload?handler=Create", new() { ["ReviewToken"] = review + "invalid" }))
            Assert.That(await tampered.Content.ReadAsStringAsync(), Does.Contain("review is invalid"));
        using var created = await Post("/edi/upload?handler=Create", new() { ["ReviewToken"] = review });
        var orderPath = await AssertRedirect(created);
        using var repeated = await Post("/edi/upload?handler=Create", new() { ["ReviewToken"] = review });
        Assert.That(await AssertRedirect(repeated), Is.EqualTo(orderPath));
        var orderId = Guid.Parse(orderPath.Split('/').Last());
        await using var db = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        var order = await db.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId);
        Assert.Multiple(() =>
        {
            Assert.That(order.Status, Is.EqualTo(DERP.Sales.OrderStatus.Draft));
            Assert.That(order.CustomerPurchaseOrderNumber, Is.EqualTo("PO123"));
            Assert.That(order.CustomerId, Is.EqualTo(customerId));
            Assert.That(order.Lines.Single().UnitPrice, Is.EqualTo(10));
            Assert.That(order.ShipToId, Is.Null);
            Assert.That(order.CreatedBy, Is.EqualTo("web-dev"));
        });
        using var viewOnly = await UploadEdi(source.Replace("**VP*", "**BP*"), partnerId);
        var blocked = await viewOnly.Content.ReadAsStringAsync();
        Assert.That(blocked, Does.Contain("Cannot create a sales order").And.Contain("Generic X12 viewer").And.Not.Contain("Create draft sales order"));
    }
}
