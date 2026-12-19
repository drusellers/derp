using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

[HtmlTargetElement("filter-bar")]
public sealed class FilterBarTagHelper : TagHelper
{
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "form";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "filter-bar");
        output.Attributes.SetAttribute("method", "get");
        output.Attributes.SetAttribute("autocomplete", "off");
        output.Attributes.SetAttribute("role", "search");
        output.Attributes.SetAttribute("aria-label", "Search and filters");
        output.PostContent.AppendHtml("""<button type="submit">Search</button>""");
    }
}
