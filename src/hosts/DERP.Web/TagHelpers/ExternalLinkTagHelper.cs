using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

/// <summary>Consistent visual and accessible cues for links opening another browsing context.</summary>
[HtmlTargetElement("a", Attributes = "target")]
public sealed class ExternalLinkTagHelper : TagHelper
{
    public override int Order => 1000;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var target = output.Attributes["target"]?.Value?.ToString();
        if (string.IsNullOrWhiteSpace(target)
            || target.Equals("_self", StringComparison.OrdinalIgnoreCase)
            || target.Equals("_parent", StringComparison.OrdinalIgnoreCase)
            || target.Equals("_top", StringComparison.OrdinalIgnoreCase)) return;

        var rel = (output.Attributes["rel"]?.Value?.ToString() ?? "")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!rel.Contains("noopener", StringComparer.OrdinalIgnoreCase)) rel.Add("noopener");
        output.Attributes.SetAttribute("rel", string.Join(" ", rel));
        // Lucide external-link: inline SVG works without JavaScript or an icon font.
        output.PostContent.AppendHtml("""
            <svg class="external-link-icon" aria-hidden="true" focusable="false" xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M15 3h6v6"/><path d="M10 14 21 3"/><path d="M21 14v5a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5"/></svg><span class="sr-only"> (opens in a new tab)</span>
            """);
    }
}
