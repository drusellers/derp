using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DERP.EdiIntegration;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    [Test]
    public async Task Edi_receive_retains_original_bytes_and_links_canonical_inspection_pages()
    {
        var payload = Encoding.UTF8.GetBytes("\uFEFF\r\n" + InboundSample);
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(Hidden(await Get("/edi/receive"), "__RequestVerificationToken")), "__RequestVerificationToken");
        content.Add(new ByteArrayContent(payload), "DocumentFile", "<script>receipt.x12");
        using var received = await client.PostAsync("/edi/receive", content);
        var path = await AssertRedirect(received);
        Assert.That(path, Does.StartWith("/edi/documents/"));
        var html = await Get(path);
        Assert.That(html, Does.Contain("&lt;script&gt;receipt.x12").And.Contain("Original interchange")
            .And.Contain("edi-hierarchy").And.Contain("/edi/transactions/"));
        Assert.That(await Get("/edi/inbox"), Does.Contain(path));
        Assert.That(await Get("/edi/outbox"), Does.Contain("No retained documents"));
        using var download = await client.GetAsync(path + "?handler=Payload");
        Assert.That(await download.Content.ReadAsByteArrayAsync(), Is.EqualTo(payload));
        Assert.That(download.Headers.CacheControl?.NoStore, Is.True);
        var id = Guid.Parse(path.Split('/').Last());
        await using var db = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        var transaction = await db.Transactions.AsNoTracking().SingleAsync(x => x.DocumentId == id);
        var transactionHtml = await Get("/edi/transactions/" + transaction.Id);
        Assert.That(transactionHtml, Does.Contain(path).And.Contain("Processing history").And.Contain("inbound-inspection"));
        using var missing = await client.GetAsync("/edi/documents/" + Guid.NewGuid());
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var missingTransaction = await client.GetAsync("/edi/transactions/" + Guid.NewGuid());
        Assert.That(missingTransaction.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Edi_receive_retains_malformed_content_but_requires_antiforgery()
    {
        using (var noToken = new MultipartFormDataContent())
        {
            noToken.Add(new ByteArrayContent([0xff]), "DocumentFile", "bad.x12");
            using var denied = await client.PostAsync("/edi/receive", noToken);
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(Hidden(await Get("/edi/receive"), "__RequestVerificationToken")), "__RequestVerificationToken");
        content.Add(new ByteArrayContent([0xff]), "DocumentFile", "bad.x12");
        using var received = await client.PostAsync("/edi/receive", content);
        var html = await Get(await AssertRedirect(received));
        Assert.That(html, Does.Contain("Invalid").And.Contain("invalid-x12-envelope").And.Contain("cannot be displayed as UTF-8"));
    }

    [Test]
    public async Task Edi_CLI_receipts_are_visible_through_the_web_and_API()
    {
        var file = Path.Combine(Path.GetTempPath(), "derp-edi-receipt-" + Guid.NewGuid() + ".x12");
        await File.WriteAllTextAsync(file, InboundSample);
        try
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var code = await new DERP.CLI.CliApp(TextReader.Null, output, error).RunAsync(
                ["--connection", connectionString, "--actor", "edi-cli-test", "--json", "edi", "receive", file]);
            Assert.That(code, Is.Zero, error.ToString());
            using var result = JsonDocument.Parse(output.ToString());
            var id = result.RootElement.GetProperty("id").GetGuid();
            Assert.That(await Get("/edi/documents/" + id), Does.Contain("edi-cli-test"));
            using var api = await client.GetFromJsonAsync<JsonDocument>("/api/oms/edi/documents/" + id);
            Assert.That(api!.RootElement.GetProperty("data").GetProperty("document").GetProperty("source").GetString(), Is.EqualTo("cli"));
            using var showOutput = new StringWriter();
            var shown = await new DERP.CLI.CliApp(TextReader.Null, showOutput, error).RunAsync(
                ["--connection", connectionString, "--json", "edi", "document", "show", id.ToString()]);
            Assert.That(shown, Is.Zero, error.ToString());
            using var detail = JsonDocument.Parse(showOutput.ToString());
            Assert.That(detail.RootElement.GetProperty("document").GetProperty("id").GetGuid(), Is.EqualTo(id));
        }
        finally { File.Delete(file); }
    }

    [Test]
    public async Task Edi_API_uses_the_same_receipt_boundary_and_problem_details()
    {
        const string api = "/api/oms/edi";
        using (var denied = await client.PostAsJsonAsync(api + "/documents", new { payload = Encoding.UTF8.GetBytes("bad edi") }))
        {
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(denied.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        }
        using var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            var payload = Encoding.UTF8.GetBytes("malformed API receipt");
            using var received = await client.PostAsJsonAsync(api + "/documents", new { payload, originalFilename = "api.x12" });
            Assert.That(received.StatusCode, Is.EqualTo(HttpStatusCode.Created), await received.Content.ReadAsStringAsync());
            using var document = await client.GetFromJsonAsync<JsonDocument>(received.Headers.Location);
            var source = document!.RootElement.GetProperty("data").GetProperty("document");
            Assert.That(source.GetProperty("envelopeStatus").GetString(), Is.EqualTo("Invalid"));
            Assert.That(source.GetProperty("rawPayload").GetBytesFromBase64(), Is.EqualTo(payload));
            var id = source.GetProperty("id").GetGuid();
            Assert.That(await Get("/edi/documents/" + id), Does.Contain("api.x12"));
            using var list = await client.GetFromJsonAsync<JsonDocument>(api + "/documents");
            Assert.That(list!.RootElement.GetProperty("data").EnumerateArray().Any(x => x.GetProperty("id").GetGuid() == id), Is.True);
            using var missing = await client.GetAsync(api + "/transactions/" + Guid.NewGuid());
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(missing.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }
}
