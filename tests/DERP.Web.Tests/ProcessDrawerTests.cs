using System.Text.RegularExpressions;
using DERP.Processes;
using DERP.Web.Pages;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;

namespace DERP.Web.Tests;

public sealed class ProcessDrawerTests
{
    public static IEnumerable<TestCaseData> Routes
    {
        get
        {
            foreach (var pipeline in new[] { "OrderToCash", "ProcureToPay" })
            {
                foreach (var page in new[] { "Index", "New", "Details" })
                    yield return new TestCaseData($"/{pipeline}/Orders/{page}", "order");
                foreach (var page in new[] { "Index", "Details" })
                    yield return new TestCaseData($"/{pipeline}/Invoices/{page}", "invoice");
                foreach (var page in new[] { "Index", "New", "Details" })
                    yield return new TestCaseData($"/{pipeline}/{(pipeline == "OrderToCash" ? "Receipts" : "Payments")}/{page}", "cash");
            }
            yield return new TestCaseData("/OrderToCash/Orders/Charges", "order");
        }
    }

    [TestCaseSource(nameof(Routes))]
    public void Known_routes_have_a_document_stage(string page, string stage)
    {
        var position = ProcessMap.ResolveAction(page, "unknown");
        Assert.That(position, Is.Not.Null);
        Assert.That(position!.CurrentStage, Is.EqualTo(stage));
        Assert.That(position.Definition, Is.SameAs(page.StartsWith("/OrderToCash/") ? ProcessMap.OrderToCash : ProcessMap.ProcureToPay));
    }

    [TestCase("Schedule", "schedule")]
    [TestCase("PreviewSchedule", "schedule")]
    [TestCase("Ship", "goods")]
    [TestCase("Receive", "goods")]
    [TestCase("PrepareInvoice", "invoice")]
    [TestCase("AssignPayment", "prepayment")]
    [TestCase("Submit", "order")]
    [TestCase("ChangeLine", "order")]
    [TestCase("Revise", "order")]
    [TestCase("Close", "order")]
    [TestCase("Cancel", "order")]
    public void Resolved_order_actions_orient_both_pipelines(string action, string stage)
    {
        foreach (var pipeline in new[] { "OrderToCash", "ProcureToPay" })
            Assert.That(ProcessMap.ResolveAction($"/{pipeline}/Orders/Details", action)!.CurrentStage, Is.EqualTo(stage));
    }

    [TestCase("Apply", "apply")]
    [TestCase("Post", "invoice")]
    [TestCase("Cancel", "invoice")]
    public void Invoice_actions_distinguish_posting_and_settlement(string action, string stage)
    {
        foreach (var pipeline in new[] { "OrderToCash", "ProcureToPay" })
            Assert.That(ProcessMap.ResolveAction($"/{pipeline}/Invoices/Details", action)!.CurrentStage, Is.EqualTo(stage));
    }

    [TestCase("/ProcureToPay/SupplierItems")]
    [TestCase("/Planning/Proposals/Index")]
    [TestCase("/Finance/Index")]
    [TestCase("/MasterData/Items/Index")]
    [TestCase(null)]
    public void Unrelated_pages_have_no_drawer(string? page) => Assert.That(ProcessMap.Resolve(page), Is.Null);

    [Test]
    public void Definitions_have_three_lanes_and_connected_valid_stages()
    {
        foreach (var definition in new[] { ProcessMap.OrderToCash, ProcessMap.ProcureToPay })
        {
            Assert.That(definition.Lanes.Count, Is.EqualTo(3));
            Assert.That(definition.Stages.Select(s => s.Id).Distinct().Count(), Is.EqualTo(7));
            foreach (var stage in definition.Stages)
                Assert.That(definition.Lanes.Any(l => l.Id == stage.Lane), Is.True);
            var main = definition.Stages.Where(s => !s.IsBranch).ToArray();
            for (var i = 1; i < main.Length; i++)
                Assert.That(definition.Edges, Does.Contain(new ProcessEdge(main[i - 1].Id, main[i].Id)));
            Assert.That(definition.Edges, Does.Contain(new ProcessEdge("order", "prepayment")));
            foreach (var edge in definition.Edges)
                Assert.That(definition.Stages.Any(s => s.Id == edge.From) && definition.Stages.Any(s => s.Id == edge.To), Is.True);
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Shared_drawer_is_closed_read_only_and_has_one_current_stage(bool purchasing, bool enabled)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?> { ["Processes:Enabled"] = enabled.ToString() });
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var action = new ActionContext(new DefaultHttpContext { RequestServices = services }, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Pages/Shared/_ProcessDrawer.cshtml", false);
        Assert.That(view.Success, Is.True);
        var data = new ViewDataDictionary<ProcessPosition>(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = new(purchasing ? ProcessMap.ProcureToPay : ProcessMap.OrderToCash, "prepayment")
        };
        using var writer = new StringWriter();
        await view.View!.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        if (!enabled) { Assert.That(html.Trim(), Is.Empty); return; }
        Assert.That(html, Does.Contain("<details class=\"process-drawer\">").And.Contain("You are here: Assign prepayment"));
        Assert.That(Regex.Matches(html, "aria-current=\"step\"").Count, Is.EqualTo(1));
        Assert.That(Regex.Matches(html, "class=\"process-map__lane\"").Count, Is.EqualTo(3));
        Assert.That(html, Does.Contain("Optional branch").And.Contain("not a completion checklist"));
        Assert.That(html, Does.Not.Contain("<a ").And.Not.Contain("<form").And.Not.Contain("<button").And.Not.Contain(" open"));
    }
}

public sealed partial class WebWriteTests
{
    private static void AssertProcessDrawer(string html, string label)
    {
        Assert.That(Regex.Matches(html, "<details class=\"process-drawer\">").Count, Is.EqualTo(1));
        Assert.That(html.IndexOf("<details class=\"process-drawer\">", StringComparison.Ordinal), Is.LessThan(html.IndexOf("<h1", StringComparison.Ordinal)));
        var drawer = Regex.Match(html, "<details class=\"process-drawer\">.*?</details>", RegexOptions.Singleline).Value;
        Assert.That(drawer, Does.Contain("You are here: " + label));
        Assert.That(Regex.Matches(drawer, "aria-current=\"step\"").Count, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Process_drawer_tracks_screens_selected_actions_and_failed_posts(bool purchasing)
    {
        await using var guidedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Processes:Enabled"] = "true" })));
        client.Dispose();
        client = guidedFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var root = purchasing ? "/procure-to-pay" : "/order-to-cash";
        var partner = "MAP-" + Guid.NewGuid().ToString("N")[..8];
        await Master(purchasing ? "vendors" : "customers", partner, "Process map partner");
        var order = await Create(root + "/orders/new", new() { ["Input.PartnerNumber"] = partner, ["Input.Date"] = "2026-01-15" });
        foreach (var path in new[] { root + "/orders", root + "/orders/new", order })
            AssertProcessDrawer(await Get(path), purchasing ? "Purchase order" : "Order");
        if (!purchasing) AssertProcessDrawer(await Get(order + "/charges"), "Order");
        AssertProcessDrawer(await Get(root + "/invoices"), purchasing ? "Vendor invoice" : "Invoice");
        var cash = purchasing ? "/payments" : "/receipts";
        foreach (var path in new[] { root + cash, root + cash + "/new" })
            AssertProcessDrawer(await Get(path), purchasing ? "Record vendor payment" : "Record customer receipt");
        foreach (var (operation, label) in new[] { ("Schedule", "Schedule"), (purchasing ? "Receive" : "Ship", purchasing ? "Receive goods" : "Ship"), ("PrepareInvoice", purchasing ? "Vendor invoice" : "Invoice"), ("AssignPayment", "Assign prepayment") })
            AssertProcessDrawer(await Get(order + "?operation=" + operation), label);
        using var failed = await Post(order, new()
        {
            ["Input.Action"] = "Schedule", ["Input.CommandId"] = Guid.NewGuid().ToString(), ["Input.LineNumber"] = "not-a-number"
        });
        AssertProcessDrawer(await failed.Content.ReadAsStringAsync(), "Schedule");
        Assert.That(await Get("/procure-to-pay/supplier-items"), Does.Not.Contain("<details class=\"process-drawer\">"));
    }
}
