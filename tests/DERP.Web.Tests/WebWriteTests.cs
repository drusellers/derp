using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.GL;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Tests;

[NonParallelizable]
public sealed class WebWriteTests
{
    private string connectionString = null!;
    private DerpWebApiTests.DerpWebApplicationFactory factory = null!;
    private HttpClient client = null!;

    [OneTimeSetUp]
    public async Task SetUp()
    {
        var settings = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DERP_WEB_TEST_POSTGRES_CONNECTION_STRING")
            ?? ModuleContexts.DesignTimeConnection) { Database = "derp_web_writes_" + Guid.NewGuid().ToString("N") };
        connectionString = settings.ConnectionString;
        var contexts = ModuleContexts.CreateAll(connectionString);
        try
        {
            foreach (var context in contexts) await context.Database.MigrateAsync();
            var gl = contexts.OfType<GlDbContext>().Single();
            gl.AddRange(new Account("1000", "Cash", AccountType.Asset), new Account("1100", "AR", AccountType.Asset),
                new Account("1200", "Inventory", AccountType.Asset), new Account("2000", "AP", AccountType.Liability),
                new Account("2100", "Received not invoiced", AccountType.Liability), new Account("4000", "Revenue", AccountType.Revenue));
            await gl.SaveChangesAsync();
        }
        finally { foreach (var context in contexts) await context.DisposeAsync(); }
        factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString,
            ["Sales:Accounts:Receivables"] = "1100", ["Sales:Accounts:Revenue"] = "4000", ["Sales:Accounts:Cash"] = "1000",
            ["Purchasing:Accounts:Inventory"] = "1200", ["Purchasing:Accounts:ReceivedNotInvoiced"] = "2100",
            ["Purchasing:Accounts:Payables"] = "2000", ["Purchasing:Accounts:Cash"] = "1000",
        });
        client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [OneTimeTearDown]
    public async Task TearDown()
    {
        client?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
        if (connectionString is not null)
        {
            await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
            await db.Database.EnsureDeletedAsync(); // Only the uniquely generated database above.
        }
    }

    [Test]
    public async Task Gl_can_create_accounts_append_validate_and_post_but_not_edit_posted_journals()
    {
        var accountPath = await Create("/finance/accounts/new", new()
        {
            ["Input.Number"] = "1010", ["Input.Name"] = "Web cash", ["Input.Type"] = "0", ["Input.IsActive"] = "true",
        });
        var edit = await Get(accountPath + "/edit");
        using var changed = await Post(accountPath + "/edit", new()
        {
            ["Input.Number"] = "1010", ["Input.Name"] = "Renamed web cash", ["Input.Type"] = "0", ["Input.IsActive"] = "true",
            ["Input.Version"] = Hidden(edit, "Input.Version"),
        });
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var path = await Create("/finance/journals/new", new()
        {
            ["Input.Description"] = "Manual web journal", ["Input.Date"] = "2026-01-15",
        });
        await Append(path, "1010", "12.34", "0");
        var unbalanced = await Get(path);
        Assert.That(unbalanced, Does.Contain("equal debits and credits"));
        using (var rejected = await Post(path + "?handler=Post", new() { ["version"] = Hidden(unbalanced, "version") }))
            Assert.That(await rejected.Content.ReadAsStringAsync(), Does.Contain("equal debits and credits"));
        await Append(path, "4000", "0", "12.34");
        var html = await Get(path);
        using var posted = await Post(path + "?handler=Post", new() { ["version"] = Hidden(html, "version") });
        Assert.That(posted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var postedHtml = await Get(path);
        Assert.Multiple(() =>
        {
            Assert.That(postedHtml, Does.Contain("web-dev"));
            Assert.That(postedHtml, Does.Contain("immutable"));
            Assert.That(postedHtml, Does.Not.Contain("Append posting"));
        });
        using var illegal = await Post(path + "?handler=Add", new()
        {
            ["version"] = Hidden(html, "version"), ["accountNumber"] = "1010", ["debit"] = "1", ["credit"] = "0",
        });
        Assert.That(illegal.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var id = Guid.Parse(path.Split('/').Last());
        var journal = await db.JournalEntries.Include(j => j.Postings).SingleAsync(j => j.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(journal.Status, Is.EqualTo(JournalEntryStatus.Posted));
            Assert.That(journal.Postings.Count, Is.EqualTo(2));
            Assert.That(journal.CreatedBy, Is.EqualTo("web-dev"));
        });
    }

    [TestCase("customers")]
    [TestCase("vendors")]
    [TestCase("locations")]
    public async Task Shared_masters_support_auto_numbers_rename_deactivate_and_stale_edit_detection(string kind)
    {
        var path = await Master(kind, null, "Created " + kind);
        var original = await Get(path);
        var number = Hidden(original, "Input.Number");
        var version = Hidden(original, "Input.Version");
        var values = new Dictionary<string, string>
        {
            ["Input.Number"] = number, ["Input.Name"] = "Changed " + kind, ["Input.Version"] = version,
            ["Input.IsActive"] = "false", ["Input.ContactName"] = "Contact", ["Input.Email"] = "person@example.com",
        };
        using var saved = await Post(path, values);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var html = await Get(path);
        Assert.That(html, Does.Contain("Changed " + kind));
        using var stale = await Post(path, values);
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Item_stocking_unit_is_immutable_and_price_precision_is_not_silently_rounded()
    {
        var path = await Master("items", "PRECISE", "Precision item");
        var html = await Get(path);
        var values = new Dictionary<string, string>
        {
            ["Input.Number"] = "PRECISE", ["Input.Name"] = "Precision item", ["Input.StockingUnit"] = "BOX",
            ["Input.StandardPrice"] = "1.2345", ["Input.Version"] = Hidden(html, "Input.Version"),
        };
        using var invalidUnit = await Post(path, values);
        Assert.That(await invalidUnit.Content.ReadAsStringAsync(), Does.Contain("Stocking unit cannot be changed"));
        values["Input.StockingUnit"] = "EA";
        values["Input.StandardPrice"] = "1.23456";
        using var invalidPrice = await Post(path, values);
        Assert.That(await invalidPrice.Content.ReadAsStringAsync(), Does.Contain("without rounding"));
    }

    [Test]
    public async Task Duplicate_master_keys_render_form_feedback_and_customer_ranked_search_works()
    {
        await Master("customers", "SEARCHABLE", "Searchable partner");
        using var duplicate = await PostNew("/master-data/customers/new", new()
        {
            ["Input.Number"] = "SEARCHABLE", ["Input.Name"] = "Duplicate", ["Input.IsActive"] = "true",
        });
        Assert.That(await duplicate.Content.ReadAsStringAsync(), Does.Contain("already in use"));
        var search = await Get("/master-data/customers?Search=Searchable");
        Assert.That(search, Does.Contain("Searchable partner"));
    }

    [Test]
    public async Task Browser_writes_require_antiforgery_tokens()
    {
        using var response = await client.PostAsync("/finance/journals/new", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Id"] = Guid.NewGuid().ToString(), ["Input.Date"] = "2026-01-15", ["Input.Description"] = "No CSRF token",
        }));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Browser_can_execute_purchase_to_pay_then_order_to_cash_with_source_journals()
    {
        await Master("customers", "FLOW-C", "Flow customer");
        await Master("vendors", "FLOW-V", "Flow vendor");
        await Master("items", "FLOW-I", "Flow item");
        await Master("locations", "FLOW-L", "Flow location");
        var purchase = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-V", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = "FLOW-I", ["Input.Quantity"] = "2", ["Input.Price"] = "10" });
        await OrderAction(purchase, "Submit");
        await OrderAction(purchase, "Schedule");
        // Retrying the same receive command does not duplicate stock or accrual journals.
        var receiveId = Guid.NewGuid().ToString();
        await OrderAction(purchase, "Receive", new() { ["Input.CommandId"] = receiveId, ["Input.Quantity"] = "2" });
        await OrderAction(purchase, "Receive", new() { ["Input.CommandId"] = receiveId, ["Input.Quantity"] = "2" });
        var vendorInvoice = await OrderAction(purchase, "PrepareInvoice", new() { ["Input.VendorInvoiceNumber"] = "V-FLOW-1" });
        await InvoiceAction(vendorInvoice, "Post");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-V", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "20", ["Input.Reference"] = "Vendor bank",
        });
        await PostFund(payment);
        var paymentNumber = await FundNumber(payment);
        await InvoiceAction(vendorInvoice, "Apply", new() { ["Input.PaymentNumber"] = paymentNumber, ["Input.Amount"] = "20" });
        await OrderAction(purchase, "Close");

        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "FLOW-I", ["Input.Quantity"] = "2", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule");
        await OrderAction(sale, "Ship", new() { ["Input.Quantity"] = "2" });
        var invoice = await OrderAction(sale, "PrepareInvoice");
        await InvoiceAction(invoice, "Post");
        var receipt = await Create("/order-to-cash/receipts/new", new()
        {
            ["Input.PartnerNumber"] = "FLOW-C", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "40", ["Input.Reference"] = "Customer bank",
        });
        await PostFund(receipt);
        await InvoiceAction(invoice, "Apply", new() { ["Input.ReceiptNumber"] = await FundNumber(receipt), ["Input.Amount"] = "40" });
        await OrderAction(sale, "Close");
        var salesHtml = await Get(sale);
        var purchaseHtml = await Get(purchase);
        Assert.Multiple(() =>
        {
            Assert.That(salesHtml, Does.Contain("FullyInvoiced"));
            Assert.That(salesHtml, Does.Contain("Settled"));
            Assert.That(salesHtml, Does.Contain("Closed"));
            Assert.That(salesHtml, Does.Contain("Recorded evidence"));
            Assert.That(purchaseHtml, Does.Contain("FullyReceived"));
            Assert.That(purchaseHtml, Does.Contain("Settled"));
            Assert.That(purchaseHtml, Does.Contain("Receipt accrual journal"));
        });
        await using var db = new GlDbContext(ModuleContexts.Options<GlDbContext>("gl", connectionString));
        var processJournals = await db.JournalEntries.AsNoTracking().Where(j => j.SourceModule != null).Include(j => j.Postings).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(processJournals, Has.Count.EqualTo(5));
            Assert.That(processJournals.All(j => j.Status == JournalEntryStatus.Posted && j.PostedBy == "web-dev"), Is.True);
            Assert.That(processJournals.All(j => j.Postings.Sum(p => p.Debit - p.Credit) == 0), Is.True);
        });
        var journalId = processJournals[0].Id;
        var sourceJournal = await Get("/finance/journals/" + journalId);
        Assert.That(sourceJournal, Does.Not.Contain("Append posting"));
    }

    [Test]
    public async Task Shipping_without_stock_renders_the_domain_trace_without_mutating_documents()
    {
        await Master("customers", "BLOCK-C", "Blocked customer");
        await Master("items", "BLOCK-I", "Blocked item");
        await Master("locations", "BLOCK-L", "Blocked location");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "BLOCK-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "BLOCK-I", ["Input.Quantity"] = "1", ["Input.Price"] = "10" });
        await OrderAction(sale, "Submit");
        using var blocked = await Post(sale, new()
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "Ship", ["Input.Date"] = "2026-01-15",
            ["Input.LineNumber"] = "1", ["Input.LocationCode"] = "BLOCK-L", ["Input.Quantity"] = "1",
        });
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("Blocked operation"));
        // A failed shipment leaves no downstream document that would prevent cancellation.
        await OrderAction(sale, "Cancel", new() { ["Input.Reason"] = "No stock available" });
        Assert.That(await Get(sale), Does.Contain("Cancelled"));
    }

    [Test]
    public async Task Missing_posting_mapping_is_form_feedback_and_does_not_post_a_payment()
    {
        await Master("vendors", "NO-MAP-V", "Missing mapping vendor");
        var payment = await Create("/procure-to-pay/payments/new", new()
        {
            ["Input.PartnerNumber"] = "NO-MAP-V", ["Input.Date"] = "2026-01-15", ["Input.Amount"] = "10", ["Input.Reference"] = "Unposted",
        });
        await using var missing = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = connectionString, ["Purchasing:Accounts:Inventory"] = "",
        });
        using var otherClient = missing.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = await otherClient.GetStringAsync(payment);
        using var response = await otherClient.PostAsync(payment, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Hidden(html, "__RequestVerificationToken"),
            ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15",
        }));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Configure Purchasing:Accounts:Inventory"));
        Assert.That(await Get(payment), Does.Contain("Draft"));
    }

    [Test]
    public async Task Planning_web_and_http_support_setup_previews_scheduling_replay_and_incomplete_inputs()
    {
        var vendorPath = await Master("vendors", "PLAN-V", "Planning vendor");
        var itemPath = await Master("items", "PLAN-I", "Planning item");
        var locationPath = await Master("locations", "PLAN-L", "Planning location");
        Guid MasterId(string path) => Guid.Parse(Regex.Match(path, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}").Value);
        var itemId = MasterId(itemPath);
        var vendorId = MasterId(vendorPath);
        var locationId = MasterId(locationPath);
        const string setup = "/procure-to-pay/supplier-items";
        using (var saved = await Post(setup, new()
        {
            ["ItemNumber"] = "PLAN-I", ["Input.VendorNumber"] = "PLAN-V", ["Input.LeadTimeDays"] = "3",
        })) await AssertRedirect(saved);
        Assert.That(await Get(setup + "?ItemNumber=PLAN-I"), Does.Contain("PLAN-V"));
        using (var invalid = await Post(setup, new()
        {
            ["ItemNumber"] = "PLAN-I", ["Input.VendorNumber"] = "PLAN-V", ["Input.LeadTimeDays"] = "-1",
        })) Assert.That(await invalid.Content.ReadAsStringAsync(), Does.Contain("between 0 and 3650"));

        var purchase = await Create("/procure-to-pay/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PLAN-V", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(purchase, "AddLine", new() { ["Input.ItemNumber"] = "PLAN-I", ["Input.Quantity"] = "4", ["Input.Price"] = "10" });
        await OrderAction(purchase, "Submit");
        await Master("customers", "PLAN-C", "Planning customer");
        var sale = await Create("/order-to-cash/orders/new", new()
        {
            ["Input.PartnerNumber"] = "PLAN-C", ["Input.Date"] = "2026-01-15",
        });
        await OrderAction(sale, "AddLine", new() { ["Input.ItemNumber"] = "PLAN-I", ["Input.Quantity"] = "8", ["Input.Price"] = "20" });
        await OrderAction(sale, "Submit");
        await OrderAction(sale, "Schedule", new() { ["Input.LocationCode"] = "PLAN-L" });
        var shortagePath = $"/api/planning/shortages?itemId={itemId}&locationId={locationId}&planningDate=2026-01-15";
        using (var result = await client.GetFromJsonAsync<JsonDocument>(shortagePath))
            Assert.That(result!.RootElement.GetProperty("data").GetProperty("isComplete").GetBoolean(), Is.False);
        Assert.That(await Get("/planning/shortages?ItemNumber=PLAN-I&LocationCode=PLAN-L&PlanningDate=2026-01-15"),
            Does.Contain("UnscheduledSupply"));

        await using var db = new DERP.Purchasing.PurchasingDbContext(ModuleContexts.Options<DERP.Purchasing.PurchasingDbContext>("purchasing", connectionString));
        var orderId = Guid.Parse(purchase.Split('/').Last());
        var lineId = await db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == orderId).Select(l => l.Id).SingleAsync();
        var schedulePath = $"/api/purchasing/orders/{orderId}/lines/{lineId}/schedule";
        var request = new { commandId = Guid.NewGuid(), locationId, expectedDate = "2026-01-15" };
        // Unsafe requests require both the cookie and header token, even in local dev/test mode.
        using (var noToken = await client.PostAsJsonAsync(schedulePath, request))
            Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        try
        {
            using (var preview = await client.PostAsJsonAsync(schedulePath + "/preview", request))
            {
                Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK), await preview.Content.ReadAsStringAsync());
                Assert.That(await db.LineSchedules.AnyAsync(l => l.Id == lineId), Is.False);
            }
            using (var browserPreview = await Post(purchase, new()
            {
                ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = "PreviewSchedule",
                ["Input.LineNumber"] = "1", ["Input.LocationCode"] = "PLAN-L", ["Input.Date"] = "2026-01-15",
            }))
                Assert.That(await browserPreview.Content.ReadAsStringAsync(), Does.Contain("Advisory only; no schedule changed"));
            using (var blockedPreview = await client.PostAsJsonAsync(schedulePath + "/preview", new { locationId, expectedDate = "2026-01-14" }))
            {
                Assert.That(blockedPreview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                using var result = JsonDocument.Parse(await blockedPreview.Content.ReadAsStringAsync());
                Assert.That(result.RootElement.GetProperty("data").GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
            }
            using (var blocked = await client.PostAsJsonAsync(schedulePath, new { commandId = Guid.NewGuid(), locationId, expectedDate = "2026-01-14" }))
            {
                Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(blocked.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
                using var result = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
                Assert.That(result.RootElement.GetProperty("evaluation").GetProperty("outcome").GetString(), Is.EqualTo("blocked"));
            }
            using (var missingOrder = await client.PostAsJsonAsync($"/api/purchasing/orders/{Guid.NewGuid()}/lines/{lineId}/schedule/preview", request))
                Assert.That(missingOrder.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            for (var i = 0; i < 2; i++)
            {
                using var saved = await client.PostAsJsonAsync(schedulePath, request);
                Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
            }
            Assert.That(await db.LineSchedules.CountAsync(l => l.Id == lineId), Is.EqualTo(1));
            Assert.That(await Get(purchase), Does.Contain("Expected 2026-01-15"));
            using (var changed = await client.PostAsJsonAsync(schedulePath, new { request.commandId, locationId, expectedDate = "2026-01-16" }))
                Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using (var supplier = await client.PutAsJsonAsync($"/api/purchasing/supplier-items/{vendorId}/{itemId}", new { leadTimeDays = 5 }))
                Assert.That(supplier.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using (var invalid = await client.PutAsJsonAsync($"/api/purchasing/supplier-items/{vendorId}/{itemId}", new { leadTimeDays = -1 }))
                Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            using (var missing = await client.PutAsJsonAsync($"/api/purchasing/supplier-items/{vendorId}/{itemId}", new { }))
                Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await missing.Content.ReadAsStringAsync());
            using (var links = await client.GetFromJsonAsync<JsonDocument>($"/api/purchasing/supplier-items?itemId={itemId}"))
                Assert.That(links!.RootElement.GetProperty("data")[0].GetProperty("leadTimeDays").GetInt32(), Is.EqualTo(5));
            using (var complete = await client.GetFromJsonAsync<JsonDocument>(shortagePath))
            {
                var data = complete!.RootElement.GetProperty("data");
                Assert.That(data.GetProperty("isComplete").GetBoolean(), Is.True);
                Assert.That(data.GetProperty("calculation").GetProperty("totalShortage").GetDecimal(), Is.EqualTo(4));
            }
            var planningHtml = await Get("/planning/shortages?ItemNumber=PLAN-I&LocationCode=PLAN-L&PlanningDate=2026-01-15");
            Assert.That(planningHtml, Does.Contain("EXPEDITE required"));
            Assert.That(planningHtml, Does.Contain("PurchaseOrderLine"));
            using (var missing = await client.GetAsync($"/api/planning/shortages?itemId={Guid.NewGuid()}&locationId={locationId}&planningDate=2026-01-15"))
                Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            using (var invalid = await client.GetAsync($"/api/purchasing/supplier-items?itemId={itemId}&limit=0"))
                Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
    }

    private async Task<string> Master(string kind, string? number, string name) => await Create($"/master-data/{kind}/new", new()
    {
        ["Input.Number"] = number ?? "", ["Input.Name"] = name, ["Input.IsActive"] = "true",
        ["Input.StockingUnit"] = "EA", ["Input.StandardPrice"] = "5",
    });

    private async Task Append(string path, string account, string debit, string credit)
    {
        var html = await Get(path);
        using var response = await Post(path + "?handler=Add", new()
        {
            ["version"] = Hidden(html, "version"), ["accountNumber"] = account, ["debit"] = debit, ["credit"] = credit,
        });
        await AssertRedirect(response);
    }

    private async Task<string> OrderAction(string path, string action, Dictionary<string, string>? extras = null)
    {
        var values = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = action, ["Input.Date"] = "2026-01-15",
            ["Input.DueDate"] = "2026-02-15", ["Input.LineNumber"] = "1", ["Input.LocationCode"] = "FLOW-L",
        };
        foreach (var pair in extras ?? []) values[pair.Key] = pair.Value;
        using var response = await Post(path, values);
        return await AssertRedirect(response);
    }

    private async Task InvoiceAction(string path, string action, Dictionary<string, string>? extras = null)
    {
        var values = new Dictionary<string, string>
        {
            ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.Action"] = action, ["Input.Date"] = "2026-01-15",
        };
        foreach (var pair in extras ?? []) values[pair.Key] = pair.Value;
        using var response = await Post(path, values);
        await AssertRedirect(response);
    }

    private async Task PostFund(string path)
    {
        using var response = await Post(path, new() { ["commandId"] = Guid.NewGuid().ToString(), ["date"] = "2026-01-15" });
        await AssertRedirect(response);
    }

    private async Task<string> FundNumber(string path)
    {
        var html = await Get(path);
        return Regex.Match(html, @"<h1>(?:Customer receipt|Vendor payment) ([^<]+)</h1>").Groups[1].Value;
    }

    private async Task<string> Create(string path, Dictionary<string, string> values)
    {
        using var response = await PostNew(path, values);
        return await AssertRedirect(response);
    }

    private async Task<HttpResponseMessage> PostNew(string path, Dictionary<string, string> values)
    {
        var html = await Get(path);
        foreach (var name in new[] { "Input.Id", "Input.CommandId", "Input.NewId" })
        {
            var value = Hidden(html, name, required: false);
            if (value.Length > 0) values[name] = value;
        }
        return await Post(path, values);
    }

    private async Task<HttpResponseMessage> Post(string path, Dictionary<string, string> values)
    {
        var html = await Get(path.Split('?')[0]);
        var token = Hidden(html, "__RequestVerificationToken", required: false);
        if (token.Length == 0) token = Hidden(await Get("/finance/journals/new"), "__RequestVerificationToken");
        values["__RequestVerificationToken"] = token;
        return await client.PostAsync(path, new FormUrlEncodedContent(values));
    }

    private async Task<string> Get(string path)
    {
        using var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string> AssertRedirect(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        return response.Headers.Location!.ToString();
    }

    private static string Hidden(string html, string name, bool required = true)
    {
        var pattern = "<input(?=[^>]*name=\"" + Regex.Escape(name) + "\")(?=[^>]*value=\"([^\"]*)\")[^>]*>";
        var match = Regex.Match(html, pattern);
        if (required) Assert.That(match.Success, Is.True, "Missing form input: " + name);
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}
