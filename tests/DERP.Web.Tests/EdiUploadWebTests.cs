using System.Net;
using System.Text;
using DERP.EDI;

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
            Assert.That(html, Does.Contain("Generic X12 viewer").And.Contain("PO101").And.Contain("PART1")
                .And.Contain("Baseline Item Data").And.Contain("PO103")
                .And.Contain("Unit or Basis for Measurement Code").And.Contain("Each")
                .And.Contain("Purchase Order"));
            Assert.That(html, Does.Not.Contain("Create draft sales order").And.Not.Contain("data-edi-upload")
                .And.Contain("Clear and upload another").And.Contain("data-newline-separator")
                .And.Contain("data-envelope=\"ISA\"").And.Contain("data-envelope=\"GS\"")
                .And.Contain("data-envelope=\"ST\""));
            Assert.That(html, Does.Contain("edi-segment__number\">001.</span>")
                .And.Contain("edi-segment__tag\">PO1</span>")
                .And.Contain("edi-segment__label\">Baseline Item Data</strong>")
                .And.Contain("edi-segment__count"));
            Assert.That(result.Headers.CacheControl?.NoStore, Is.True);
        }
        using (var malformed = await UploadEdi("not edi"))
            Assert.That(await malformed.Content.ReadAsStringAsync(), Does.Not.Contain("Canonical X12 text")
                .And.Contain("validation-summary-errors").And.Contain("data-edi-upload"));
        Assert.That(await Get("/edi/upload"), Does.Contain("data-edi-upload").And.Not.Contain("data-document-text"));
        using (var oversized = await UploadEdi(new string('x', 256_001)))
            Assert.That(await oversized.Content.ReadAsStringAsync(), Does.Contain("256 KB"));
        using (var missing = await UploadEdi(InboundSample, token: false))
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var doc = X12Codec.Read(InboundSample);
        doc.Segments.Insert(4, new("N1", ["ST", "<script>alert(1)</script>"]));
        doc.Segments.Insert(5, new("ZZZ", ["UNKNOWN"]));
        doc.Segments.Single(s => s.Tag == "SE").Elements[0] = "7";
        using var escaped = await UploadEdi(X12Codec.Write(doc));
        var escapedHtml = await escaped.Content.ReadAsStringAsync();
        Assert.That(escapedHtml, Does.Contain("&lt;script&gt;").And.Not.Contain("<script>alert(1)</script>")
            .And.Contain("Party Identification").And.Contain("Ship To")
            .And.Contain("ZZZ01").And.Contain("Not yet documented").And.Contain("UNKNOWN"));
    }

    [Test]
    public void Edi_hierarchy_preserves_groups_transactions_trailers_and_segment_order()
    {
        var document = X12Codec.Read(InboundSample);
        var transaction = document.Segments.Skip(2).Take(5).ToList();
        document.Segments.InsertRange(7, transaction);
        document.Segments.Single(s => s.Tag == "GE").Elements[0] = "2";
        var secondGroup = document.Segments.Skip(1).Take(12).ToList();
        document.Segments.InsertRange(13, secondGroup);
        document.Segments[^1].Elements[0] = "2";
        document = X12Codec.Read(X12Codec.Write(document));
        var root = DERP.Web.Pages.Edi.X12SegmentNode.Build(document).Single();
        Assert.That(root.Segment.Tag, Is.EqualTo("ISA"));
        Assert.That(root.DisplayNumber, Is.EqualTo("001"));
        Assert.That(root.Children.Select(n => n.Segment.Tag), Is.EqualTo(new[] { "GS", "GS", "IEA" }));
        foreach (var group in root.Children.Take(2))
        {
            Assert.That(group.Children.Select(n => n.Segment.Tag), Is.EqualTo(new[] { "ST", "ST", "GE" }));
            foreach (var tx in group.Children.Take(2))
                Assert.That(tx.Children.Select(n => n.Segment.Tag), Is.EqualTo(new[] { "BEG", "PO1", "CTT", "SE" }));
        }
        static IEnumerable<int> Numbers(DERP.Web.Pages.Edi.X12SegmentNode node) =>
            new[] { node.Number }.Concat(node.Children.SelectMany(Numbers));
        Assert.That(Numbers(root), Is.EqualTo(Enumerable.Range(1, document.Segments.Count)));
    }

    [Test]
    public async Task Edi_upload_is_view_only_even_when_a_partner_is_posted()
    {
        var page = await Get("/edi/upload");
        Assert.That(page, Does.Contain("data-drop-zone").And.Contain("Upload and view")
            .And.Not.Contain("name=\"PartnerId\"").And.Not.Contain("name=\"ReviewToken\""));
        using var uploaded = await UploadEdi(InboundSample, Guid.NewGuid());
        var html = await uploaded.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Generic X12 viewer")
            .And.Not.Contain("Create draft sales order").And.Not.Contain("ReviewToken"));
        using var create = await Post("/edi/upload?handler=Create", new() { ["ReviewToken"] = "invalid" });
        Assert.That(create.StatusCode, Is.Not.EqualTo(HttpStatusCode.Redirect));
    }
}
