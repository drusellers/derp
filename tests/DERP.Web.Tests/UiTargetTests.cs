using DERP.Web.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DERP.Web.Tests;

public sealed class UiTargetTests
{
    private static (UiTargetIdentity Identity, ViewContext View) Create()
    {
        var fields = new[] { new UiFieldDefinition("number", "widget", "customer-details", "Number", "Read-only number.", "text", false, false, ["ReadCustomer"]) };
        var view = new ViewContext { HttpContext = new DefaultHttpContext(), ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) };
        return (new(new UiTargetRegistry(fields, [])), view);
    }
    [Test]
    public void Repeated_widgets_have_distinct_target_identity_without_changing_html_id()
    {
        var (identity, view) = Create();
        view.ViewData[UiTargetIdentity.ScopeKey] = new UiRenderScope("customer", "main", "customer-details", "code-1");
        var first = identity.Attributes(view, "field", "number");
        view.ViewData[UiTargetIdentity.ScopeKey] = new UiRenderScope("customer", "main", "customer-details", "code-2");
        var second = identity.Attributes(view, "field", "number");
        Assert.That(first["data-ui-target"], Is.Not.EqualTo(second["data-ui-target"]));
        Assert.That(first.ContainsKey("id"), Is.False);
        Assert.That(first["data-field-key"], Is.EqualTo("number"));
    }
    [Test]
    public void Unregistered_targets_fail_instead_of_emitting_guessed_identifiers()
    {
        var (identity, view) = Create();
        view.ViewData[UiTargetIdentity.ScopeKey] = new UiRenderScope("customer", "main", "customer-details", "code-1");
        Assert.Throws<InvalidOperationException>(() => identity.Attributes(view, "field", "unknown"));
    }
}
