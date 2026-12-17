using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions;
using DERP.Customers;
using DERP.EdiIntegration;
using DERP.Inventory;
using DERP.Migrations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace DERP.Web.Tests;

public sealed partial class WebWriteTests
{
    private sealed class EdiFixtureActor : ICurrentActor { public string ActorId => "edi-master-fixture"; }
    private sealed class EdiFixtureAccess : IOperationAuthorizer
    { public Task<bool> IsAllowed(string operation, Guid resource, CancellationToken ct = default) => Task.FromResult(true); }

    private async Task<(Guid Partner, Guid Customer, Guid Item, Guid Green, Guid Ship, Guid Bill)> ShirtWebMasters()
    {
        await EnrollInboundPartner();
        await Master("items", "SHIRT-BLUE-L", "Blue shirt large");
        await Master("items", "SHIRT-GREEN-M", "Green shirt medium");
        await using var edi = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        await using var items = new InventoryDbContext(ModuleContexts.Options<InventoryDbContext>("inventory", connectionString));
        var partner = await edi.Partners.AsNoTracking().SingleAsync();
        var item = await items.Items.SingleAsync(x => x.Number == "PART1");
        var green = await items.Items.SingleAsync(x => x.Number == "SHIRT-GREEN-M");
        var ship = Guid.NewGuid(); var bill = Guid.NewGuid();
        await using var source = NpgsqlDataSource.Create(connectionString);
        var addresses = new CustomerAddressOperations(source, TimeProvider.System, new EdiFixtureActor(), new EdiFixtureAccess());
        await addresses.CreatePair(partner.CustomerId!.Value,
            new(bill, "BILL", new("ACME BILLING", "42 Shirt Street", null, "Austin", "TX", "78701", "US")),
            new(ship, "STORE-42", new("ACME STORE 42", "42 Shirt Street", null, "Austin", "TX", "78701", "US")));
        return (partner.Id, partner.CustomerId.Value, item.Id, green.Id, ship, bill);
    }
    private static async Task<string> ShirtWebSource()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        return await File.ReadAllTextAsync(Path.Combine(root!.FullName, "test-data/edi/acme-shirts-850.x12"));
    }

    [Test]
    public async Task Edi_shirt_business_resolves_references_across_UI_API_CLI_and_creates_one_addressed_draft()
    {
        var masters = await ShirtWebMasters();
        using (var tokens = await client.GetFromJsonAsync<JsonDocument>("/api/antiforgery"))
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", tokens!.RootElement.GetProperty("data").GetProperty("requestToken").GetString());
        var up = new SavePartnerItemReference(Guid.NewGuid(), masters.Partner, "UP", "000123456789", masters.Green, true, Guid.Empty);
        try
        {
            using var saved = await client.PutAsJsonAsync($"/api/oms/edi/partners/{masters.Partner}/item-references/{up.Id}", up);
            Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK), await saved.Content.ReadAsStringAsync());
        }
        finally { client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); }
        var locationPath = $"/edi/partners/{masters.Partner}/location-references";
        var locationHtml = await Get(locationPath);
        using (var ship = await Post(locationPath, new()
        {
            ["NewId"] = Hidden(locationHtml, "NewId"), ["ExpectedVersion"] = Hidden(locationHtml, "ExpectedVersion"),
            ["LocationRole"] = "ST", ["Qualifier"] = "92", ["ExternalIdentifier"] = "0042", ["AddressId"] = masters.Ship.ToString(), ["IsActive"] = "true"
        })) Assert.That(await AssertRedirect(ship), Is.EqualTo(locationPath));
        var billRequest = new SavePartnerLocationReference(Guid.NewGuid(), masters.Partner, "BT", "92", "BILL", masters.Bill, true, Guid.Empty);
        using var cliOutput = new StringWriter(); using var cliError = new StringWriter();
        var cli = await new DERP.CLI.CliApp(new StringReader(JsonSerializer.Serialize(billRequest)), cliOutput, cliError).RunAsync(
            ["--connection", connectionString, "--actor", "edi-reference-operator", "--json", "edi", "location-reference", "save", "-"]);
        Assert.That(cli, Is.Zero, cliError.ToString());
        var text = await ShirtWebSource();
        var id = await ReceiveInboundTransaction(text);
        var path = "/edi/transactions/" + id;
        using var preview = await Post(path + "?handler=Preview", new());
        var html = await preview.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("unknown-item-reference").And.Contain("ACME-BLUE-M").And.Not.Contain("Create draft sales order"));
        var mappingPath = WebUtility.HtmlDecode(Regex.Match(html, "href=\"([^\"]*item-references[^\"]*ExternalIdentifier=ACME-BLUE-M[^\"]*)\"").Groups[1].Value);
        Assert.That(mappingPath, Is.Not.Empty);
        var mappingHtml = await Get(mappingPath);
        Assert.That(Hidden(mappingHtml, "Qualifier"), Is.EqualTo("BP"));
        using (var mapped = await Post(mappingPath, new()
        {
            ["NewId"] = Hidden(mappingHtml, "NewId"), ["ExpectedVersion"] = Hidden(mappingHtml, "ExpectedVersion"),
            ["Qualifier"] = "BP", ["ExternalIdentifier"] = "ACME-BLUE-M", ["ItemId"] = masters.Item.ToString(),
            ["IsActive"] = "true", ["ReturnTransactionId"] = id.ToString()
        })) Assert.That(await AssertRedirect(mapped), Is.EqualTo(path));
        using var reviewed = await Post(path + "?handler=Preview", new());
        html = await reviewed.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Resolved Ship-to").And.Contain("STORE-42").And.Contain("42 Shirt Street")
            .And.Contain("Resolved Bill-to").And.Contain("SHIRT-BLUE-L").And.Contain("SHIRT-GREEN-M"));
        using (var processed = await Post(path + "?handler=Process", new()
        { ["ReviewFingerprint"] = Hidden(html, "ReviewFingerprint"), ["Confirmed"] = "true" }))
            Assert.That(await AssertRedirect(processed), Is.EqualTo(path));
        await using var edi = new EdiDbContext(ModuleContexts.Options<EdiDbContext>("edi", connectionString));
        var transaction = await edi.Transactions.AsNoTracking().SingleAsync(x => x.Id == id);
        var orderId = transaction.ResultResourceId!.Value;
        Assert.That(await Get("/sales/orders/" + orderId), Does.Contain(path));
        await using var sales = new DERP.Sales.SalesDbContext(ModuleContexts.Options<DERP.Sales.SalesDbContext>("sales", connectionString));
        var order = await sales.SalesOrders.Include(x => x.Lines).SingleAsync(x => x.Id == orderId);
        Assert.That(order.Status, Is.EqualTo(DERP.Sales.OrderStatus.Draft)); Assert.That(order.Lines, Has.Count.EqualTo(3));
        Assert.That(order.ShipToId, Is.EqualTo(masters.Ship)); Assert.That(order.BillToId, Is.EqualTo(masters.Bill));
        var duplicate = await ReceiveInboundTransaction(text.Replace("000000001", "000000009").Replace("*0001~", "*0009~"));
        var duplicatePath = "/edi/transactions/" + duplicate;
        using var duplicatePreview = await Post(duplicatePath + "?handler=Preview", new());
        var duplicateHtml = await duplicatePreview.Content.ReadAsStringAsync();
        Assert.That(duplicateHtml, Does.Contain("duplicate-business-transaction").And.Contain("Associate existing sales order"));
        using (var linked = await Post(duplicatePath + "?handler=Process", new()
        { ["ReviewFingerprint"] = Hidden(duplicateHtml, "ReviewFingerprint"), ["Confirmed"] = "true" })) await AssertRedirect(linked);
        var changed = await ReceiveInboundTransaction(text.Replace("*10*EA*15.00", "*11*EA*15.00"));
        using var conflict = await Post("/edi/transactions/" + changed + "?handler=Preview", new());
        Assert.That(await conflict.Content.ReadAsStringAsync(), Does.Contain("business-content-conflict").And.Not.Contain("Create draft sales order"));
        Assert.That(await sales.SalesOrders.CountAsync(x => x.CustomerId == masters.Customer), Is.EqualTo(1));
        Assert.That(await sales.Operations.CountAsync(x => x.SalesOrderId == orderId), Is.EqualTo(1));
        using var metrics = await client.GetFromJsonAsync<JsonDocument>("/api/oms/edi/metrics");
        var counts = metrics!.RootElement.GetProperty("data");
        Assert.That(counts.GetProperty("documentsToday").GetInt64(), Is.EqualTo(3));
        Assert.That(counts.GetProperty("processed").GetInt64(), Is.EqualTo(2));
        Assert.That(counts.GetProperty("attention").GetInt64(), Is.EqualTo(1));
        Assert.That(counts.GetProperty("unresolvedItems").GetInt64(), Is.Zero);
        var workspace = await Get("/edi");
        Assert.That(workspace, Does.Match("""(?s)<dt>Needs attention</dt>\s*<dd>1</dd>""")
            .And.Match("""(?s)<dt>Processed</dt>\s*<dd>2</dd>""")
            .And.Contain("edi-metric--attention").And.Contain($"href=\"/edi/transactions/{changed}\"")
            .And.Contain("""<th scope="row">850</th><td class="edi-count">3</td>"""));
    }

    [Test]
    public async Task Edi_workspace_is_composed_from_nine_actual_data_widgets_without_seeded_metrics()
    {
        var html = await Get("/edi");
        Assert.That(html, Does.Contain("EDI Management").And.Contain("Documents received today").And.Contain("No retained transactions")
            .And.Contain("No retained processing activity").And.Contain("/edi/attention"));
        Assert.That(html, Does.Match("""(?s)data-region-key="summary">\s*<section[^>]*data-widget-key="edi.attention".*?<dt>Needs attention</dt>\s*<dd>0</dd>""")
            .And.Match("""(?s)data-region-key="exceptions">\s*<section[^>]*data-widget-key="edi.unresolved-items".*?<dt>Unresolved items</dt>\s*<dd>0</dd>""")
            .And.Match("""(?s)data-region-key="main">\s*<section[^>]*data-widget-key="edi.recent"[^>]*>\s*<h2>Recent processing activity</h2>""")
            .And.Match("""(?s)data-region-key="aside">\s*<section[^>]*data-widget-key="edi.volume"[^>]*>\s*<h2>Transaction volume by type</h2>""")
            .And.Contain("""<details class="edi-workspace__guide">""").And.Not.Contain("edi-metric--attention"));
        var widgets = factory.Services.GetRequiredService<DERP.UserInterfaceManagement.WidgetRegistry>().All.Where(x => x.Module == "DERP.EdiIntegration").ToArray();
        Assert.That(widgets, Has.Length.EqualTo(9));
        Assert.That(widgets.All(x => x.Usage.Interaction == DERP.UserInterfaceManagement.WidgetInteraction.Display), Is.True);
        using var metrics = await client.GetFromJsonAsync<JsonDocument>("/api/oms/edi/metrics");
        var data = metrics!.RootElement.GetProperty("data");
        Assert.That(data.GetProperty("documentsToday").GetInt64(), Is.Zero); Assert.That(data.GetProperty("processed").GetInt64(), Is.Zero);
        Assert.That(data.GetProperty("volume").GetArrayLength(), Is.Zero);
        Assert.That(await Get("/edi/attention"), Does.Contain("No transactions currently require attention"));
        var nav = factory.Services.GetRequiredService<DERP.UserInterfaceManagement.NavigationRegistry>();
        Assert.That(nav.Starters.Single(x => x.Name == "EDI Management").Groups.SelectMany(x => x.Destinations), Does.Contain("edi-attention"));
    }

    [Test]
    public async Task Edi_reference_forms_preserve_versioning_antiforgery_route_identity_and_encoding()
    {
        var masters = await ShirtWebMasters();
        var path = $"/edi/partners/{masters.Partner}/item-references";
        var html = await Get(path);
        var values = new Dictionary<string, string>
        {
            ["NewId"] = Hidden(html, "NewId"), ["ExpectedVersion"] = Hidden(html, "ExpectedVersion"),
            ["Qualifier"] = "BP", ["ExternalIdentifier"] = "<script>alert(1)</script>", ["ItemId"] = masters.Item.ToString(), ["IsActive"] = "true"
        };
        using (var denied = await client.PostAsync(path, new FormUrlEncodedContent(values))) Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using (var saved = await Post(path, values)) await AssertRedirect(saved);
        html = await Get(path);
        Assert.That(html, Does.Contain("&lt;script&gt;alert(1)&lt;/script&gt;").And.Not.Contain("<script>alert(1)</script>"));
        var id = Guid.Parse(values["NewId"]);
        var editPath = path + "/" + id;
        var edit = await Get(editPath);
        Assert.That(Hidden(edit, "ExternalIdentifier"), Is.EqualTo(values["ExternalIdentifier"]));
        values["ExpectedVersion"] = Guid.NewGuid().ToString();
        using (var stale = await Post(editPath, values)) Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using (var missing = await client.GetAsync(path + "/" + Guid.NewGuid())) Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var collectionWithQueryId = await Get(path + "?id=" + id);
        Assert.That(Hidden(collectionWithQueryId, "ExpectedVersion"), Is.EqualTo(Guid.Empty.ToString()));
    }

    [Test]
    public async Task Edi_mapping_and_dashboard_permissions_do_not_follow_layout_or_navigation_visibility()
    {
        var masters = await ShirtWebMasters();
        await using var deniedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        { services.RemoveAll<IOperationAuthorizer>(); services.AddScoped<IOperationAuthorizer>(_ => new ResourceAccess("MaintainEdiReferences")); }));
        using var denied = deniedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var form = await denied.GetAsync($"/edi/partners/{masters.Partner}/item-references");
        Assert.That(form.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await using var noMetricsFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        { services.RemoveAll<IOperationAuthorizer>(); services.AddScoped<IOperationAuthorizer>(_ => new ResourceAccess("ReadEdiDashboard")); }));
        using var noMetrics = noMetricsFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var workspace = await noMetrics.GetAsync("/edi"); Assert.That(workspace.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var api = await noMetrics.GetAsync("/api/oms/edi/metrics"); Assert.That(api.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(api.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        await using var noRecentFactory = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        { services.RemoveAll<IOperationAuthorizer>(); services.AddScoped<IOperationAuthorizer>(_ => new ResourceAccess("ReadEdiRecentActivity")); }));
        using var noRecent = noRecentFactory.CreateClient();
        var overview = await noRecent.GetStringAsync("/edi");
        Assert.That(overview, Does.Contain("Processing summary").And.Contain("Transaction volume by type")
            .And.Not.Contain("Recent processing activity"));
    }
}
