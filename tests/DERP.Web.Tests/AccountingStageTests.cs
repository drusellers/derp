using System.Text.RegularExpressions;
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

public sealed class AccountingStageTests
{
    [TestCase(AccountingPhase.Prepare, "vendor invoice")]
    [TestCase(AccountingPhase.ReviewPost, "vendor invoice")]
    [TestCase(AccountingPhase.Prepare, "customer invoice")]
    [TestCase(AccountingPhase.ReviewPost, "customer invoice")]
    [TestCase(AccountingPhase.Prepare, "vendor payment")]
    [TestCase(AccountingPhase.ReviewPost, "vendor payment")]
    [TestCase(AccountingPhase.Prepare, "customer receipt")]
    [TestCase(AccountingPhase.ReviewPost, "customer receipt")]
    public async Task Both_icons_remain_visible_with_exactly_one_current_stage_and_safe_learning_link(AccountingPhase phase, string document)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Derp"] = "Host=127.0.0.1;Port=1;Database=unavailable;Username=none;Password=none;Timeout=1"
        });
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "Stage test"));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>().GetView(null, "/Pages/Shared/_AccountingStage.cshtml", false);
        Assert.That(view.Success, Is.True);
        using var writer = new StringWriter();
        var stage = new AccountingStage(phase, document);
        var context = new ViewContext(action, view.View!,
            new ViewDataDictionary<AccountingStage>(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = stage },
            new TempDataDictionary(http, services.GetRequiredService<ITempDataProvider>()), writer, new HtmlHelperOptions());
        await view.View!.RenderAsync(context);
        AssertStage(writer.ToString(), stage.Number);
    }

    internal static void AssertStage(string html, int number)
    {
        var cue = Regex.Match(html, "<aside class=\"accounting-stage\"[\\s\\S]*?</aside>").Value;
        Assert.That(cue, Is.Not.Empty);
        var stages = Regex.Match(cue, "<ol\\b[\\s\\S]*?</ol>").Value;
        Assert.That(Regex.Matches(stages, "<svg\\b").Count, Is.EqualTo(2), "Both state icons must remain visible.");
        Assert.That(cue, Does.Contain("class=\"external-link-icon\""));
        Assert.That(Regex.Matches(cue, "aria-current=\"step\"").Count, Is.EqualTo(1));
        Assert.That(cue, Does.Contain("1. Prepare draft").And.Contain("2. Review and post"));
        Assert.That(cue, Does.Not.Contain("Stage 1 of 2").And.Not.Contain("Stage 2 of 2"));
        Assert.That(Regex.Matches(cue, "<p\\b").Count, Is.EqualTo(1), "Keep the explanation and learning link coupled below the pills.");
        Assert.That(cue, Does.Contain("accounting-stage__help").And.Contain("Why separate steps?"));
        var current = Regex.Match(cue, "<li aria-current=\"step\">[\\s\\S]*?</li>").Value;
        Assert.That(current, Does.Contain(number == 1 ? "1. Prepare draft" : "2. Review and post"));
        Assert.That(cue, Does.Contain("/learn/draft-review-post#two-stages").And.Contain("target=\"_blank\"")
            .And.Contain("rel=\"noopener\"").And.Contain("opens in a new tab"));
        Assert.That(cue, Does.Not.Contain("<form").And.Not.Contain("<button").And.Not.Contain("display: none"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Workspace_maps_only_supported_draft_operations_to_stages(bool purchasing)
    {
        var orderId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var date = new DateOnly(2026, 1, 15);
        var input = new OrderFinanceInput { CashId = cashId, InvoiceId = invoiceId };
        var cash = new OrderCashRow(cashId, "000001", "Draft", date, 100, 100, orderId, null, false, false, null, false);
        var invoice = new OrderInvoiceRow(invoiceId, "000001", "Draft", date, date, 100, 100, 0, 0, null, []);
        var workspace = new OrderWorkspace(orderId, "000001", "Partner", purchasing, true,
            new("PREPAY", 0, 0, 100, 0, true), new([cash], [invoice], false, false), "Submit", input);
        foreach (var action in OrderWorkspace.Actions)
        {
            input.Action = action;
            var expected = action == "RecordCash" ? AccountingPhase.Prepare
                : action is "PostCash" or "PostInvoice" ? AccountingPhase.ReviewPost : (AccountingPhase?)null;
            Assert.That(workspace.AccountingStage?.Phase, Is.EqualTo(expected), action);
            Assert.That(workspace.Panel?.AccountingStage, Is.EqualTo(workspace.AccountingStage));
        }
        var posted = workspace with { Snapshot = new([cash with { Status = "Posted" }], [invoice with { Status = "Posted" }], false, false) };
        foreach (var action in new[] { "PostCash", "PostInvoice", "CancelInvoice", "ApplyCash", "AssignCash", "Ship", "Receive", "Submit", null })
        {
            input.Action = action;
            Assert.That(posted.AccountingStage, Is.Null, action);
        }
    }
}
