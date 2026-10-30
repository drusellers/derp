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

public sealed class ActionPreviewTests
{
    private static ActionPreview Preview(string outcome = "blocked", string process = "sales", string operation = "SubmitOrder") =>
        new(process, new OperationPreview(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.Parse("2026-10-23T12:00:00Z"),
            operation, new DecisionEvaluation(outcome, [
                new("state", DecisionState.Failed, "<script>Draft order?</script>"),
                new("permission", DecisionState.NotEvaluated, "Permission?")
            ]) { GraphId = operation, DefinitionVersion = 1 }));

    [TestCase("blocked", "blocked", "×")]
    [TestCase("denied", "blocked", "×")]
    [TestCase("accepted", "ready", "✓")]
    [TestCase("rejected", "rejected", "!")]
    [TestCase("future", "unknown", "−")]
    public void Status_icons_do_not_treat_unknown_or_rejected_outcomes_as_success(string outcome, string status, string icon)
    {
        Assert.That(Preview(outcome).Status, Is.EqualTo(status));
        Assert.That(Preview(outcome).Icon, Is.EqualTo(icon));
        Assert.That(Preview(outcome).Title, Is.EqualTo("Submit order"));
    }

    [TestCase("sales", "SubmitOrder")]
    [TestCase("purchasing", "SubmitPurchaseOrder")]
    [TestCase("planning", "RefreshPurchaseProposals")]
    public async Task Shared_preview_encodes_checks_and_links_to_the_exact_process_and_definition(string process, string operation)
    {
        await using var factory = new DerpWebApiTests.DerpWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "Preview rendering"));
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var view = services.GetRequiredService<IRazorViewEngine>()
            .GetView(null, "/Pages/Shared/_ActionPreview.cshtml", false);
        Assert.That(view.Success, Is.True);
        var data = new ViewDataDictionary<ActionPreview>(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        { Model = Preview(process: process, operation: operation) };
        using var writer = new StringWriter();
        await view.View!.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(action.HttpContext, services.GetRequiredService<ITempDataProvider>()),
            writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        Assert.That(html, Does.Contain("data-preview-status=\"blocked\"").And.Contain("aria-hidden=\"true\"")
            .And.Contain("Predicted: Blocked").And.Contain("Not evaluated")
            .And.Contain("Rule definition version 1")
            .And.Contain("process=" + process).And.Contain("operation=" + operation).And.Contain("version=1")
            .And.Contain("&lt;script&gt;Draft order?&lt;/script&gt;")
            .And.Not.Contain("@").And.Not.Contain("<form").And.Not.Contain("<script>"));
    }

    [Test]
    public void Unknown_graphs_do_not_get_fabricated_links()
    {
        Assert.That(Preview(operation: "FutureOperation").HasGraph, Is.False);
    }
}
