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

namespace DERP.Web.Tests;

public sealed class StatusBarTests
{
    [Test]
    public async Task Shared_bar_renders_labeled_facts_and_encodes_all_supplied_text()
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var action = new ActionContext(new DefaultHttpContext { RequestServices = services },
            new RouteData(), new ActionDescriptor());
        var engine = services.GetRequiredService<IRazorViewEngine>();
        var view = engine.GetView(null, "/Pages/Shared/_StatusBar.cshtml", false);
        Assert.That(view.Success, Is.True);
        var data = new ViewDataDictionary<StatusBar>(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = new StatusBar("Document <status>",
                new("Status", "Draft", Badge: true),
                new("Name", "<script>alert(1)</script>", Detail: "Version <2>"),
                new("Customer", "<Customer>", Href: "/master-data/customers/example"))
        };
        using var writer = new StringWriter();
        var context = new ViewContext(action, view.View, data,
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()),
            writer, new HtmlHelperOptions());
        await view.View.RenderAsync(context);
        var html = writer.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<dl class=\"status-bar\" aria-label=\"Document &lt;status&gt;\">"));
            Assert.That(html, Does.Contain("<dt>Status</dt>"));
            Assert.That(html, Does.Contain("<span class=\"status-bar__badge\">Draft</span>"));
            Assert.That(html, Does.Contain("&lt;script&gt;alert(1)&lt;/script&gt;"));
            Assert.That(html, Does.Contain("Version &lt;2&gt;"));
            Assert.That(html, Does.Contain("<a href=\"/master-data/customers/example\">&lt;Customer&gt;</a>"));
            Assert.That(html, Does.Not.Contain("<script>").And.Not.Contain("role=\"status\""));
        });
    }

    [TestCase("OrderToCash", "Credit and funding", "Terms", "Credit limit", "Exposure", "Headroom", "Order funded")]
    [TestCase("OrderToCash", "Order totals", "Subtotal", "Freight", "Tax", "Total")]
    [TestCase("OrderToCash", "Sales order status", "Customer PO number")]
    [TestCase("OrderToCash", "Logistics for line {lineNumber}", "Line", "Shipped", "Remaining", "Need date", "Warehouse")]
    [TestCase("ProcureToPay", "Credit and funding", "Terms", "Credit limit", "Exposure", "Headroom", "Order funded")]
    [TestCase("ProcureToPay", "Logistics for line {lineNumber}", "Line", "Received", "Reserved for invoice", "Invoiced", "Expected date", "Warehouse")]
    public void Order_fact_groups_use_labeled_shared_bars(string process, string label, params string[] facts)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var source = File.ReadAllText(Path.Combine(root!.FullName,
            $"src/hosts/DERP.Host/Pages/{process}/Orders/Details.cshtml"));
        if (process == "OrderToCash" && label.StartsWith("Logistics", StringComparison.Ordinal))
            source = File.ReadAllText(Path.Combine(root.FullName, "src/hosts/DERP.Host/Pages/Shared/_SalesOrderLogistics.cshtml"));
        var barStart = source.IndexOf("new StatusBar(" + (label.Contains('{') ? "$" : "") + "\"" + label + "\"", StringComparison.Ordinal);
        Assert.That(barStart, Is.GreaterThanOrEqualTo(0));
        var barEnd = source.IndexOf("' />", barStart, StringComparison.Ordinal);
        var bar = source[barStart..barEnd];
        foreach (var fact in facts)
            Assert.That(bar, Does.Contain("new(\"" + fact + "\","));
    }

    [TestCase("FunctionalDesign/Details")]
    [TestCase("OrderToCash/Orders/Details")]
    [TestCase("OrderToCash/Invoices/Details")]
    [TestCase("OrderToCash/Receipts/Details")]
    [TestCase("ProcureToPay/Orders/Details")]
    [TestCase("ProcureToPay/Invoices/Details")]
    [TestCase("ProcureToPay/Payments/Details")]
    [TestCase("Finance/Journals/Details")]
    public void Document_pages_use_the_shared_component(string page)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "derp.slnx"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        var source = File.ReadAllText(Path.Combine(root!.FullName, "src/hosts/DERP.Host/Pages", page + ".cshtml"));
        Assert.That(source, Does.Contain("<partial name=\"_StatusBar\"").And.Not.Contain("interview-status"));
    }
}
