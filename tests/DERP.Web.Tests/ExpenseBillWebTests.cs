using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DERP.GL;
using DERP.Migrations;
using DERP.Payables;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DERP.Abstractions;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private async Task<(Guid Vendor, Guid Expense, Guid OtherExpense)> BillSetup()
    {
        var number = "BILL-V-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        await Master("vendors", number, "Internet supplier");
        var (expense, other) = await PurchaseExpenseChoices();
        await using var vendors = new VendorsDbContext(ModuleContexts.Options<VendorsDbContext>("vendors", connectionString));
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        return ((await vendors.Vendors.SingleAsync(v => v.Number == number)).Id,
            (await gl.Accounts.SingleAsync(a => a.Number == expense)).Id,
            (await gl.Accounts.SingleAsync(a => a.Number == other)).Id);
    }
    private async Task<HttpResponseMessage> BillApiPost(string path, object body)
    {
        using var tokens = JsonDocument.Parse(await client.GetStringAsync("/api/antiforgery"));
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", tokens.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        return await client.SendAsync(request);
    }
    private static async Task<JsonElement> BillApiData(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.GetProperty("data").Clone();
    }

    [Test]
    public async Task Subsystem_bill_options_and_commands_replace_legacy_paths_without_redirects_or_duplicate_writes()
    {
        var setup = await BillSetup();
        using (var choices = await client.GetAsync("/api/fms/payables/bill-options"))
            Assert.That(choices.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var legacy = await client.GetAsync("/api/payables/bill-options"))
            Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var id = Guid.NewGuid();
        var request = new { id, vendorId = setup.Vendor, vendorInvoiceNumber = "ROUTE-" + id, invoiceDate = "2026-01-15",
            lines = new[] { new { accountId = setup.Expense, description = "Route boundary test", amount = 10m } } };
        using (var legacyWrite = await BillApiPost("/api/payables/invoices", request))
            Assert.That(legacyWrite.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        await using var db = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        Assert.That(await db.Invoices.CountAsync(), Is.Zero);
        using (var noCsrf = await client.PostAsJsonAsync("/api/fms/payables/invoices", request))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var created = await BillApiPost("/api/fms/payables/invoices", request);
        var draft = await BillApiData(created);
        using var retry = await BillApiPost("/api/fms/payables/invoices", request);
        Assert.That((await BillApiData(retry)).GetProperty("id").GetGuid(), Is.EqualTo(draft.GetProperty("id").GetGuid()));
        Assert.That(await db.Invoices.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Expense_bill_API_creates_reviews_posts_pays_and_applies_with_CSRF_versions_and_retries()
    {
        var setup = await BillSetup();
        var id = Guid.NewGuid();
        var date = "2026-01-15";
        var body = new { id, vendorId = setup.Vendor, vendorInvoiceNumber = "NET-" + id, invoiceDate = date,
            lines = new[] { new { accountId = setup.Expense, description = "Internet", amount = 50m },
                new { accountId = setup.OtherExpense, description = "Service", amount = 25m } } };
        using (var noCsrf = await client.PostAsJsonAsync("/api/fms/payables/invoices", body))
            Assert.That(noCsrf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var created = await BillApiPost("/api/fms/payables/invoices", body);
        var draft = await BillApiData(created);
        Assert.That(draft.GetProperty("kind").GetInt32(), Is.EqualTo(1));
        Assert.That(draft.GetProperty("status").GetInt32(), Is.Zero);
        Assert.That(draft.GetProperty("expenseLines").GetArrayLength(), Is.EqualTo(2));
        Assert.That(draft.TryGetProperty("purchaseOrderId", out _), Is.False);
        using var replay = await BillApiPost("/api/fms/payables/invoices", body);
        Assert.That((await BillApiData(replay)).GetProperty("version").GetGuid(), Is.EqualTo(draft.GetProperty("version").GetGuid()));
        using var preview = await client.GetAsync($"/api/fms/payables/invoices/{id}/posting-preview?accountingDate={date}");
        Assert.That((await BillApiData(preview)).GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("posted"));
        using var stale = await BillApiPost($"/api/fms/payables/invoices/{id}/post", new { commandId = Guid.NewGuid(), expectedVersion = Guid.NewGuid(), accountingDate = date });
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var post = new { commandId = Guid.NewGuid(), expectedVersion = draft.GetProperty("version").GetGuid(), accountingDate = date };
        using var posted = await BillApiPost($"/api/fms/payables/invoices/{id}/post", post);
        var journal = (await BillApiData(posted)).GetProperty("journalEntryId").GetGuid();
        using var repeatedPost = await BillApiPost($"/api/fms/payables/invoices/{id}/post", post);
        Assert.That((await BillApiData(repeatedPost)).GetProperty("journalEntryId").GetGuid(), Is.EqualTo(journal));
        var paymentId = Guid.NewGuid();
        using var paymentResponse = await BillApiPost("/api/fms/payables/payments", new { id = paymentId, vendorId = setup.Vendor, paymentDate = date, amount = 25m, reference = "Bank transfer already sent" });
        var payment = await BillApiData(paymentResponse);
        using var postedPayment = await BillApiPost($"/api/fms/payables/payments/{paymentId}/post", new { commandId = Guid.NewGuid(), expectedVersion = payment.GetProperty("version").GetGuid(), accountingDate = date });
        await BillApiData(postedPayment);
        using var billRead = await client.GetAsync($"/api/fms/payables/invoices/{id}");
        using var paymentRead = await client.GetAsync($"/api/fms/payables/payments/{paymentId}");
        var currentBill = await BillApiData(billRead); var currentPayment = await BillApiData(paymentRead);
        using var application = await BillApiPost($"/api/fms/payables/invoices/{id}/applications", new { id = Guid.NewGuid(), paymentId,
            invoiceVersion = currentBill.GetProperty("version").GetGuid(), paymentVersion = currentPayment.GetProperty("version").GetGuid(), amount = 25m, applicationDate = date });
        await BillApiData(application);
        using var statement = await client.GetAsync($"/api/fms/payables/vendors/{setup.Vendor}/statement?asOf={date}");
        Assert.That((await BillApiData(statement)).GetProperty("balance").GetDecimal(), Is.EqualTo(50));
        using var history = await client.GetAsync($"/api/fms/payables/invoices/{id}/history");
        Assert.That((await BillApiData(history)).GetArrayLength(), Is.EqualTo(3));
        Assert.That(await Get($"/procure-to-pay/invoices/{id}"), Does.Contain("Expense bill lines").And.Not.Contain(">Source order</a>"));
    }

    [Test]
    public async Task Expense_bill_API_rejects_malformed_lines_and_invalid_pagination_without_creating_documents()
    {
        var setup = await BillSetup();
        var id = Guid.NewGuid();
        using var invalid = await BillApiPost("/api/fms/payables/invoices", new {
            id, vendorId = setup.Vendor, vendorInvoiceNumber = "INVALID-" + id, invoiceDate = "2026-01-15",
            lines = new object?[] { null }
        });
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var missingCancel = await BillApiPost($"/api/fms/payables/invoices/{Guid.NewGuid()}/cancel",
            new { commandId = Guid.NewGuid(), expectedVersion = Guid.NewGuid(), reason = "Unknown invoice" });
        Assert.That(missingCancel.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var badPage = await client.GetAsync("/api/fms/payables/invoices?limit=0");
        Assert.That(badPage.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var badLookup = await client.GetAsync("/api/fms/payables/bill-options?limit=101");
        Assert.That(badLookup.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        await using var ap = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        Assert.That(await ap.Invoices.AnyAsync(i => i.Id == id), Is.False);
    }

    [Test]
    public async Task Expense_bill_UI_adds_lines_preserves_errors_and_redirects_to_shared_invoice_review()
    {
        var setup = await BillSetup();
        await using var vendors = new VendorsDbContext(ModuleContexts.Options<VendorsDbContext>("vendors", connectionString));
        await using var gl = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var vendor = await vendors.Vendors.SingleAsync(v => v.Id == setup.Vendor);
        var expense = await gl.Accounts.SingleAsync(a => a.Id == setup.Expense);
        const string path = "/procure-to-pay/invoices/new";
        var html = await Get(path);
        var values = new Dictionary<string, string> { ["Input.Id"] = Hidden(html, "Input.Id"), ["Input.VendorNumber"] = vendor.Number,
            ["Input.VendorInvoiceNumber"] = "WEB-" + Guid.NewGuid(), ["Input.Date"] = "2026-01-15",
            ["Input.Lines[0].AccountNumber"] = expense.Number, ["Input.Lines[0].Description"] = "Internet <service>", ["Input.Lines[0].Amount"] = "-1" };
        using (var invalid = await Post(path, values))
        {
            var returned = await invalid.Content.ReadAsStringAsync();
            Assert.That(returned, Does.Contain("validation-summary-errors").And.Contain("Internet &lt;service&gt;"));
            Assert.That(Hidden(returned, "Input.Id"), Is.EqualTo(values["Input.Id"]));
        }
        values["Input.Lines[0].Amount"] = "100";
        using (var add = await Post(path + "?handler=AddLine", values))
        {
            var returned = await add.Content.ReadAsStringAsync();
            Assert.That(returned, Does.Contain("Input.Lines[1].Amount"));
            Assert.That(Hidden(returned, "Input.Id"), Is.EqualTo(values["Input.Id"]));
        }
        using var saved = await Post(path, values);
        await AssertRedirect(saved);
        Assert.That(saved.Headers.Location!.ToString(), Does.EndWith(values["Input.Id"]));
        var review = await Get(saved.Headers.Location.ToString());
        Assert.That(review, Does.Contain("Standalone expense bill").And.Contain("Internet &lt;service&gt;").And.Not.Contain(">Source order</a>"));
        await using var ap = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        Assert.That((await ap.Invoices.SingleAsync(i => i.Id == Guid.Parse(values["Input.Id"]))).Status, Is.EqualTo(DocumentStatus.Draft));
    }

    [Test]
    public async Task Expense_bill_MCP_discovers_tools_and_creates_drafts_without_automatic_posting()
    {
        var setup = await BillSetup();
        using var http = factory.CreateClient();
        await using var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp"), EnableStandaloneGetStream = false }, http);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tools = await mcp.ListToolsAsync();
        Assert.That(tools.Select(t => t.Name), Does.Contain("create_vendor_bill_draft").And.Contain("post_vendor_invoice").And.Contain("vendor_bill_options"));
        var id = Guid.NewGuid();
        var request = new { id, vendorId = setup.Vendor, vendorInvoiceNumber = "MCP-" + id, invoiceDate = "2026-01-15",
            lines = new[] { new { accountId = setup.Expense, description = "Internet", amount = 100m } } };
        var result = await mcp.CallToolAsync("create_vendor_bill_draft", new Dictionary<string, object?> { ["request"] = request });
        Assert.That(result.IsError, Is.Not.True, string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        await using var ap = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        var bill = await ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == id);
        Assert.That(bill.Status, Is.EqualTo(DocumentStatus.Draft));
        Assert.That(bill.JournalEntryId, Is.Null);
        var replay = await mcp.CallToolAsync("create_vendor_bill_draft", new Dictionary<string, object?> { ["request"] = request });
        Assert.That(replay.IsError, Is.Not.True);
        var preview = await mcp.CallToolAsync("preview_vendor_invoice_posting", new Dictionary<string, object?> { ["invoiceId"] = id, ["accountingDate"] = "2026-01-15" });
        Assert.That(preview.IsError, Is.Not.True);
        var post = await mcp.CallToolAsync("post_vendor_invoice", new Dictionary<string, object?> { ["invoiceId"] = id,
            ["request"] = new { commandId = Guid.NewGuid(), expectedVersion = bill.Version, accountingDate = "2026-01-15" } });
        Assert.That(post.IsError, Is.Not.True, string.Join("\n", post.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        var postedBill = await ap.Invoices.AsNoTracking().SingleAsync(i => i.Id == id);
        Assert.That(postedBill.Status, Is.EqualTo(DocumentStatus.Posted));
        var paymentId = Guid.NewGuid();
        var recorded = await mcp.CallToolAsync("record_vendor_payment_draft", new Dictionary<string, object?> { ["request"] =
            new { id = paymentId, vendorId = setup.Vendor, paymentDate = "2026-01-15", amount = 100m, reference = "Already paid externally" } });
        Assert.That(recorded.IsError, Is.Not.True);
        var pay = await ap.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
        var paymentPost = await mcp.CallToolAsync("post_vendor_payment", new Dictionary<string, object?> { ["paymentId"] = paymentId,
            ["request"] = new { commandId = Guid.NewGuid(), expectedVersion = pay.Version, accountingDate = "2026-01-15" } });
        Assert.That(paymentPost.IsError, Is.Not.True);
        pay = await ap.Payments.AsNoTracking().SingleAsync(p => p.Id == paymentId);
        var applied = await mcp.CallToolAsync("apply_vendor_payment", new Dictionary<string, object?> { ["invoiceId"] = id,
            ["request"] = new { id = Guid.NewGuid(), paymentId, invoiceVersion = postedBill.Version, paymentVersion = pay.Version,
                amount = 100m, applicationDate = "2026-01-15" } });
        Assert.That(applied.IsError, Is.Not.True);
        Assert.That(await ap.Applications.Where(a => a.InvoiceId == id).SumAsync(a => a.Amount), Is.EqualTo(100));
        var statement = await mcp.CallToolAsync("vendor_statement", new Dictionary<string, object?> { ["vendorId"] = setup.Vendor, ["asOf"] = "2026-01-15" });
        Assert.That(statement.IsError, Is.Not.True);
    }

    [Test]
    public async Task Expense_bill_UI_API_and_MCP_all_honor_denied_creation_without_writes()
    {
        var setup = await BillSetup();
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IOperationAuthorizer>();
            services.AddSingleton<IOperationAuthorizer>(new PostingAccess("PrepareExpenseBill"));
        }));
        using var denied = deniedFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var id = Guid.NewGuid();
        var body = new { id, vendorId = setup.Vendor, vendorInvoiceNumber = "DENIED-" + id, invoiceDate = "2026-01-15",
            lines = new[] { new { accountId = setup.Expense, description = "Internet", amount = 10m } } };
        using var tokens = JsonDocument.Parse(await denied.GetStringAsync("/api/antiforgery"));
        denied.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        using var api = await denied.PostAsJsonAsync("/api/fms/payables/invoices", body);
        Assert.That(api.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var html = await denied.GetStringAsync("/procure-to-pay/invoices/new");
        using var ui = await denied.PostAsync("/procure-to-pay/invoices/new", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken"),
            ["Input.Id"] = id.ToString()
        }));
        Assert.That(ui.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(denied.BaseAddress!, "/mcp"), EnableStandaloneGetStream = false }, denied);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tool = await mcp.CallToolAsync("create_vendor_bill_draft", new Dictionary<string, object?> { ["request"] = body });
        Assert.That(tool.IsError, Is.True);
        await using var ap = new PayablesDbContext(ModuleContexts.Options<PayablesDbContext>("payables", connectionString));
        Assert.That(await ap.Invoices.AnyAsync(i => i.Id == id), Is.False);
        Assert.That(await ap.Operations.AnyAsync(i => i.Id == id), Is.False);
    }

    [TestCase("Origin", "https://evil.example")]
    [TestCase("Origin", "http://localhost")]
    [TestCase("Sec-Fetch-Site", "same-origin")]
    [TestCase("Host", "evil.example")]
    public async Task MCP_rejects_browser_and_nonloopback_hosts_before_tool_execution(string header, string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" }) };
        request.Headers.Add(header, value);
        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
