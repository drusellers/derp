using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

/// <summary>Semantic presentation only: never queries, authorizes data or swallows business failures.</summary>
[HtmlTargetElement("entity-section", Attributes = "key,title")]
public sealed class EntitySectionTagHelper : TagHelper
{
    private static readonly object Counter = new();
    public required string Key { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public EntitySectionKind Kind { get; set; } = EntitySectionKind.FieldGroup;
    public bool Collapsible { get; set; }
    public bool Expanded { get; set; } = true;
    public bool Visible { get; set; } = true;
    public int HeadingLevel { get; set; } = 2;
    public EntitySectionState State { get; set; }
    public string? StateMessage { get; set; }
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        if (!Visible) { output.SuppressOutput(); return; }
        WidgetRegistry.RequireKey(Key);
        if (HeadingLevel is < 2 or > 4) throw new ArgumentException("Section heading level must be 2–4.");
        var items = ViewContext?.HttpContext.Items;
        var index = items?.TryGetValue(Counter, out var value) == true ? (int)value! + 1 : 1;
        if (items is not null) items[Counter] = index;
        var id = $"entity-section-{Key}-{(items is null ? context.UniqueId : index.ToString(global::System.Globalization.CultureInfo.InvariantCulture))}";
        output.TagName = Collapsible ? "details" : "section";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "entity-section entity-section--" + Kind.ToString().ToLowerInvariant());
        output.Attributes.SetAttribute("data-section-key", Key);
        output.Attributes.SetAttribute("aria-labelledby", id);
        if (Collapsible && Expanded) output.Attributes.SetAttribute("open", "open");
        if (State == EntitySectionState.Loading) output.Attributes.SetAttribute("aria-busy", "true");
        var heading = new TagBuilder("h" + HeadingLevel); heading.Attributes["id"] = id; heading.InnerHtml.Append(Title);
        if (Collapsible)
        {
            var summary = new TagBuilder("summary"); summary.InnerHtml.AppendHtml(heading); output.Content.AppendHtml(summary);
        }
        else output.Content.AppendHtml(heading);
        if (!string.IsNullOrWhiteSpace(Description))
        {
            var description = new TagBuilder("p"); description.AddCssClass("entity-section__description");
            description.InnerHtml.Append(Description); output.Content.AppendHtml(description);
        }
        var body = new TagBuilder("div"); body.AddCssClass("entity-section__content");
        if (State != EntitySectionState.Ready)
        {
            var message = new TagBuilder("p"); message.Attributes["role"] = State == EntitySectionState.Error ? "alert" : "status";
            message.AddCssClass("entity-section__state");
            message.InnerHtml.Append(StateMessage ?? State switch
            {
                EntitySectionState.Empty => "No information to display.",
                EntitySectionState.Loading => "Loading…",
                _ => "This information could not be displayed."
            });
            body.InnerHtml.AppendHtml(message);
        }
        else body.InnerHtml.AppendHtml(await output.GetChildContentAsync());
        output.Content.AppendHtml(body);
    }
}
