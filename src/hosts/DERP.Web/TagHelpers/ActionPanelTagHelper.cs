using DERP.Web.Pages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

/// <summary>Reusable action shell with encoded metadata and a child-content slot for document review/forms.</summary>
[HtmlTargetElement("action-panel", Attributes = "model")]
public sealed class ActionPanelTagHelper(IHtmlHelper html) : TagHelper
{
    public required ActionPanelModel Model { get; set; }
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Model.Id);
        var definition = Model.Definition;
        var body = await output.GetChildContentAsync();
        ((IViewContextAware)html).Contextualize(ViewContext);
        var header = await html.PartialAsync("_ActionPanelHeader", Model);
        var extraClass = output.Attributes["class"]?.Value.ToString();
        output.TagName = "section";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.RemoveAll("model");
        output.Attributes.SetAttribute("id", Model.Id);
        output.Attributes.SetAttribute("class", $"decision-action department-action action-panel {extraClass}".TrimEnd());
        output.Attributes.SetAttribute("style", $"--role-color: {definition.Owner.Color}");
        output.Attributes.SetAttribute("data-action-kind", definition.Kind.ToString());
        output.Attributes.SetAttribute("data-role", definition.Owner.Id);
        output.Attributes.SetAttribute("aria-labelledby", Model.HeadingId);
        output.Content.SetHtmlContent(header).AppendHtml("<div class=\"action-panel__body\">")
            .AppendHtml(body).AppendHtml("</div>");
    }
}
