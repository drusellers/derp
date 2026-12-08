using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

[HtmlTargetElement("entity-tabs")]
public sealed class EntityTabsTagHelper : TagHelper
{
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "nav"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-tabs");
        output.Attributes.SetAttribute("aria-label", "Record views");
        output.Attributes.SetAttribute("data-region-key", "navigation");
        var http = ViewContext?.HttpContext;
        if (http?.Features.Get<SelectedScreenTabs>() is not { } tabs) return;
        output.Content.Clear();
        foreach (var tab in tabs.Available)
        {
            var link = new TagBuilder("a");
            link.Attributes["href"] = ScreenTabSelector.Link(http.Request, tab.Key);
            if (tab.Key == tabs.Active.Key) link.Attributes["aria-current"] = "page";
            link.InnerHtml.Append(tab.Title); output.Content.AppendHtml(link);
        }
    }
}
