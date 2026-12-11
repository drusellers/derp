using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.EdiIntegration;
using DERP.Migrations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task EnrollInboundPartner()
    {
        var customer = await Master("customers", "EDI-CUSTOMER", "ACME customer");
        await Master("items", "PART1", "Shirt");
        var customerId = Guid.Parse(Regex.Match(customer, "[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value);
        var path = "/edi/partners/edit?customerId=" + customerId;
        var values = EdiValues(await Get(path), Guid.Empty);
        values["Role"] = "Customer"; values["CustomerId"] = customerId.ToString();
        values["Input.Name"] = "ACME inbound"; values["Input.UsageIndicator"] = "T"; values["Input.TransactionSets"] = "850";
        using var saved = await Post(path, values);
        await AssertRedirect(saved);
    }

    private async Task<Guid> ReceiveInboundTransaction(string text)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(Hidden(await Get("/edi/receive"), "__RequestVerificationToken")), "__RequestVerificationToken");
        content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "DocumentFile", "acme-shirts.x12");
        using var received = await client.PostAsync("/edi/receive", content);
        var path = await AssertRedirect(received);
        var documentId = Guid.Parse(path.Split('/').Last());
        await using var db = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        return (await db.Transactions.AsNoTracking().SingleAsync(x => x.DocumentId == documentId)).Id;
    }

    [Test]
    public async Task Edi_web_review_requires_explicit_confirmation_and_links_both_directions()
    {
        await EnrollInboundPartner();
        var id = await ReceiveInboundTransaction(InboundSample);
        var path = "/edi/transactions/" + id;
        using var preview = await Post(path + "?handler=Preview", new());
        var html = await preview.Content.ReadAsStringAsync();
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), html);
        Assert.That(html, Does.Contain("Resolved order lines").And.Contain("PART1").And.Contain("ACME customer")
            .And.Contain("Create draft sales order").And.Contain("Addresses, contacts, references"));
        var review = Hidden(html, "ReviewFingerprint");
        using (var unconfirmed = await Post(path + "?handler=Process", new() { ["ReviewFingerprint"] = review }))
            Assert.That(await unconfirmed.Content.ReadAsStringAsync(), Does.Contain("explicitly confirm"));
        using var processed = await Post(path + "?handler=Process", new() { ["ReviewFingerprint"] = review, ["Confirmed"] = "true" });
        Assert.That(await AssertRedirect(processed), Is.EqualTo(path));
        html = await Get(path);
        Assert.That(html, Does.Contain("Processed").And.Contain("Resulting sales order"));
        await using var db = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        var row = await db.Transactions.AsNoTracking().SingleAsync(x => x.Id == id);
        var orderPath = "/sales/orders/" + row.ResultResourceId;
        Assert.That(html, Does.Contain(orderPath));
        Assert.That(await Get(orderPath), Does.Contain(path).And.Contain("EDI purchase order PO123"));
        Assert.That(await Get("/edi/upload"), Does.Not.Contain("Create draft sales order"));
    }

    [Test]
    public async Task Edi_API_process_and_CLI_duplicate_association_share_review_and_business_identity_rules()
    {
        await EnrollInboundPartner();
        var id = await ReceiveInboundTransaction(InboundSample);
        using var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        Guid orderId;
        try
        {
            var api = "/api/oms/edi/transactions/" + id;
            using var preview = await client.PostAsync(api + "/preview", null);
            Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync());
            using var json = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
            var review = json.RootElement.GetProperty("data").GetProperty("reviewFingerprint").GetString();
            using (var unconfirmed = await client.PostAsJsonAsync(api + "/process", new { reviewFingerprint = review, confirmed = false }))
            {
                Assert.That(unconfirmed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(unconfirmed.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                using var problem = JsonDocument.Parse(await unconfirmed.Content.ReadAsStringAsync());
                Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo("processing-confirmation-required"));
            }
            using var processed = await client.PostAsJsonAsync(api + "/process", new { reviewFingerprint = review, confirmed = true });
            Assert.That(processed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await processed.Content.ReadAsStringAsync());
            using var result = JsonDocument.Parse(await processed.Content.ReadAsStringAsync());
            orderId = result.RootElement.GetProperty("data").GetProperty("resourceId").GetGuid();
            using var missing = await client.PostAsync("/api/oms/edi/transactions/" + Guid.NewGuid() + "/preview", null);
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        var duplicateId = await ReceiveInboundTransaction(InboundSample.Replace("000000001", "000000002"));
        using var previewOutput = new StringWriter(); using var errors = new StringWriter();
        string[] prefix = ["--connection", connectionString, "--actor", "edi-cli-reviewer", "--json", "edi", "transaction"];
        var previewCode = await new DERP.CLI.CliApp(TextReader.Null, previewOutput, errors).RunAsync([.. prefix, "preview", duplicateId.ToString()]);
        Assert.That(previewCode, Is.Zero, errors.ToString());
        using var cliPreview = JsonDocument.Parse(previewOutput.ToString());
        var fingerprint = cliPreview.RootElement.GetProperty("reviewFingerprint").GetString()!;
        using var noConfirmOutput = new StringWriter();
        var noConfirm = await new DERP.CLI.CliApp(TextReader.Null, noConfirmOutput, errors).RunAsync([.. prefix, "process", duplicateId.ToString(), "--review", fingerprint]);
        Assert.That(noConfirm, Is.EqualTo(2)); Assert.That(errors.ToString(), Does.Contain("processing-confirmation-required"));
        using var processOutput = new StringWriter();
        var processCode = await new DERP.CLI.CliApp(TextReader.Null, processOutput, errors).RunAsync([.. prefix, "retry", duplicateId.ToString(), "--review", fingerprint, "--confirm"]);
        Assert.That(processCode, Is.Zero, errors.ToString());
        using var cliResult = JsonDocument.Parse(processOutput.ToString());
        Assert.That(cliResult.RootElement.GetProperty("resourceId").GetGuid(), Is.EqualTo(orderId));
        Assert.That(cliResult.RootElement.GetProperty("duplicate").GetBoolean(), Is.True);
        Assert.That(await Get("/edi/transactions/" + duplicateId), Does.Contain("/sales/orders/" + orderId));
        await using var sales = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == orderId), Is.EqualTo(1));
        Assert.That((await sales.Operations.SingleAsync(x => x.Id == orderId)).Actor, Is.Not.EqualTo("edi-cli-reviewer"));
    }
}
