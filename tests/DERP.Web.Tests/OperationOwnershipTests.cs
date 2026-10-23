using DERP.Abstractions;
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

public sealed class OperationOwnershipTests
{
    [TestCase("/OrderToCash/Orders/Details", "Submit", "sales")]
    [TestCase("/OrderToCash/Orders/Details", "ChangeLine", "sales")]
    [TestCase("/OrderToCash/Orders/Details", "Schedule", "planning")]
    [TestCase("/OrderToCash/Orders/Details", "Ship", "warehouse")]
    [TestCase("/OrderToCash/Orders/Details", "AssignPayment", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "PrepareInvoice", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "RecordCash", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "PostCash", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "PostInvoice", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "CancelInvoice", "receivables")]
    [TestCase("/OrderToCash/Orders/Details", "ApplyCash", "receivables")]
    [TestCase("/ProcureToPay/Orders/Details", "RecordCash", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "PostCash", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "AssignCash", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "PostInvoice", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "CancelInvoice", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "ApplyCash", "payables")]
    [TestCase("/ProcureToPay/Orders/Details", "Submit", "purchasing")]
    [TestCase("/ProcureToPay/Orders/Details", "Receive", "warehouse")]
    [TestCase("/ProcureToPay/Orders/Details", "PrepareInvoice", "payables")]
    [TestCase("/ProcureToPay/Invoices/Details", "Apply", "payables")]
    [TestCase("/FunctionalDesign/Details", "Apply", "setup")]
    public void Action_ownership_follows_business_handoffs(string page, string action, string role)
    {
        Assert.That(OperationOwnership.ForPage(page, action)?.Id, Is.EqualTo(role));
    }

    [Test]
    public void Unmapped_pages_do_not_guess_an_owner()
    {
        Assert.That(OperationOwnership.ForPage("/Unmapped", "Submit"), Is.Null);
    }

    [Test]
    public async Task Header_shows_explicit_owner_and_selector_explains_handoffs()
    {
        var header = await Render("_DecisionActionHeader", ErpRoles.Get("sales"));
        Assert.That(header, Does.Contain("Performed by").And.Contain("data-role=\"sales\"")
            .And.Contain("fa-handshake").And.Contain("#2563eb").And.Contain("/setup/roles#sales"));
        var selector = await Render("_OperationSelector",
            new OperationSelector(Guid.NewGuid(), "order-operation-title",
                DERP.Web.Pages.OrderToCash.Orders.DetailsModel.OperationForms, "Ship"));
        Assert.That(global::System.Net.WebUtility.HtmlDecode(selector), Does.Contain("Warehouse · Ship line quantity").And.Contain("Accounts receivable · Prepare remaining invoice"));
        Assert.That(selector, Does.Contain("value=\"Ship\" selected=\"selected\""));
        Assert.That(selector, Does.Contain("fa-warehouse").And.Contain("fa-file-invoice-dollar"));
    }

    private static async Task<string> Render(string partial, object model)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var route = new RouteData();
        route.Values["page"] = "/OrderToCash/Orders/Details";
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "Partial test"));
        var action = new ActionContext(http, route, new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, $"/Pages/Shared/{partial}.cshtml", false);
        Assert.That(view.Success, Is.True);
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        using var writer = new StringWriter();
        await view.View!.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions()));
        return writer.ToString();
    }
}
