using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

public sealed record UiRenderScope(string Screen, string? Region = null, string? Widget = null, string? Instance = null);

/// <summary>Only identity and registry validation. Does not query or authorize business data.</summary>
public sealed class UiTargetIdentity(UiTargetRegistry registry)
{
    public const string ScopeKey = "Derp.UiRenderScope";
    public IDictionary<string, object> Attributes(ViewContext view, string kind, string key)
    {
        var scope = view.ViewData[ScopeKey] as UiRenderScope;
        var screen = scope?.Screen ?? view.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>()?.Key
            ?? throw new InvalidOperationException("Semantic UI targets require a screen scope.");
        var ownerKind = scope?.Widget is null ? "screen" : "widget";
        var owner = scope?.Widget ?? screen;
        if (!registry.Has(kind, ownerKind, owner, key)) throw new InvalidOperationException("Unregistered semantic UI target: " + key);
        var attributes = new Dictionary<string, object>
        {
            ["data-screen-key"] = screen, ["data-" + kind + "-key"] = key,
            ["data-ui-target"] = string.Join('/', new[] { screen, scope?.Region, scope?.Widget, scope?.Instance, kind, key }.Where(s => s is not null))
        };
        if (scope?.Region is { } region) attributes["data-region-key"] = region;
        if (scope?.Widget is { } widget) attributes["data-widget-key"] = widget;
        if (scope?.Instance is { } instance) attributes["data-widget-instance"] = instance;
        return attributes;
    }
}

[HtmlTargetElement(Attributes = "derp-field")]
[HtmlTargetElement(Attributes = "derp-action")]
public sealed class UiTargetTagHelper(UiTargetIdentity identity) : TagHelper
{
    public string? DerpField { get; set; }
    public string? DerpAction { get; set; }
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.Attributes.RemoveAll("derp-field"); output.Attributes.RemoveAll("derp-action");
        var field = string.IsNullOrEmpty(DerpField) ? null : DerpField;
        var action = string.IsNullOrEmpty(DerpAction) ? null : DerpAction;
        if (field is not null && action is not null) throw new InvalidOperationException("Use one semantic target kind per element.");
        var key = field ?? action;
        if (key is null) return; // Razor may bind a shared partial's null attribute expression as an empty string.
        foreach (var attribute in identity.Attributes(ViewContext, field is null ? "action" : "field", key))
            output.Attributes.SetAttribute(attribute.Key, attribute.Value);
    }
}
