using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

public enum EntityScreenTemplate { Master, Transaction, Editor, List }
public enum EntitySectionKind { FieldGroup, MetricGroup, RelatedCollection, Timeline, Chart, Documents }
public enum EntitySectionState { Ready, Empty, Loading, Error }

[HtmlTargetElement("entity-screen")]
public sealed class EntityScreenTagHelper : TagHelper
{
    public EntityScreenTemplate Template { get; set; } = EntityScreenTemplate.Master;
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-screen entity-screen--" + Template.ToString().ToLowerInvariant());
        output.Attributes.SetAttribute("data-screen-template", Template.ToString().ToLowerInvariant());
    }
}

[HtmlTargetElement("entity-breadcrumb")]
public sealed class EntityBreadcrumbTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "nav"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-breadcrumb");
        output.Attributes.SetAttribute("aria-label", "Breadcrumb");
        output.Attributes.SetAttribute("data-region-key", "breadcrumb");
    }
}

[HtmlTargetElement("entity-actions")]
public sealed class EntityActionsTagHelper : TagHelper
{
    public string Label { get; set; } = "Record actions";
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "nav"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-actions");
        output.Attributes.SetAttribute("aria-label", Label);
        output.Attributes.SetAttribute("data-region-key", "actions");
        var http = ViewContext?.HttpContext;
        if (CompositionGridLabel.IsEnabled(http, http?.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>()))
        {
            var heading = new TagBuilder("div");
            heading.AddCssClass("composition-grid-region-heading");
            heading.InnerHtml.AppendHtml(CompositionGridLabel.Create("Region", "actions"));
            output.PreContent.AppendHtml(heading);
        }
    }
}

[HtmlTargetElement("entity-summary")]
public sealed class EntitySummaryTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-summary");
        output.Attributes.SetAttribute("data-region-key", "summary");
    }
}

[HtmlTargetElement("entity-view")]
public sealed class EntityViewTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-view");
    }
}

[HtmlTargetElement("entity-identity", Attributes = "title")]
public sealed class EntityIdentityTagHelper : TagHelper
{
    public required string Title { get; set; }
    public string? Identifier { get; set; }
    public string? Kind { get; set; }
    public string? Status { get; set; }
    public string? Description { get; set; }
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "header"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-identity");
        output.Attributes.SetAttribute("data-region-key", "identity");
        TagBuilder Text(string tag, string text, string css)
        {
            var node = new TagBuilder(tag); node.AddCssClass(css); node.InnerHtml.Append(text); return node;
        }
        if (!string.IsNullOrWhiteSpace(Kind)) output.Content.AppendHtml(Text("p", Kind, "eyebrow"));
        output.Content.AppendHtml(Text("h1", Title, "entity-identity__title"));
        var meta = new TagBuilder("div"); meta.AddCssClass("entity-identity__meta");
        if (!string.IsNullOrWhiteSpace(Identifier)) meta.InnerHtml.AppendHtml(Text("span", Identifier, "entity-identity__identifier"));
        if (!string.IsNullOrWhiteSpace(Status)) meta.InnerHtml.AppendHtml(Text("span", Status, "entity-status"));
        output.Content.AppendHtml(meta);
        if (!string.IsNullOrWhiteSpace(Description)) output.Content.AppendHtml(Text("p", Description, "entity-identity__description"));
    }
}
