using DERP.Web.UserInterfaceManagement;
using DERP.Web.Diagnostics;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace DERP.Web.TagHelpers;

/// <summary>Renders static child content then prepared widgets; never loads data or authorizes in Razor.</summary>
[HtmlTargetElement("screen-region", Attributes = "name")]
public sealed class ScreenRegionTagHelper(IHtmlHelper html) : TagHelper
{
    public required string Name { get; set; }
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        var http = ViewContext.HttpContext;
        var screen = http.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>();
        using var region = screen is null ? null : UiDiagnostics.Start("region.render", screen.Key)?.SetTag("region.key", Name);
        try
        {
            output.TagName = "section";
            output.TagMode = TagMode.StartTagAndEndTag;
            output.Attributes.RemoveAll("name");
            output.Attributes.SetAttribute("data-region-key", Name);
            var grid = screen is not null && http.Features.Get<CompositionGrid>()?.ScreenKey == screen.Key;
            output.Content.SetHtmlContent(await output.GetChildContentAsync());
            if (grid) output.PreContent.AppendHtml(GridLabel("Region", Name));
            var composed = http.Features.Get<ComposedScreen>();
            if (screen is null || composed?.ScreenKey != screen.Key
                || !composed.Regions.TryGetValue(Name, out var widgets))
            {
                if (Name == "instructional" && !grid && output.Content.IsEmptyOrWhiteSpace) output.SuppressOutput();
                return;
            }
            ((IViewContextAware)html).Contextualize(ViewContext);
            var widgetGrid = composed.GridLayout ? new TagBuilder("div") : null;
            widgetGrid?.AddCssClass("screen-region-widgets");
            foreach (var widget in widgets)
            {
                http.RequestAborted.ThrowIfCancellationRequested();
                using var rendering = UiDiagnostics.StartWidget("widget.render", screen.Key, widget.Key, Name)
                    ?.SetTag("placement.index", widget.PlacementIndex).SetTag("process.key", widget.ProcessKey);
                try
                {
                    var container = new TagBuilder("section");
                    container.Attributes["data-widget-key"] = widget.Key;
                    if (widget.PlacementId is { } id) container.Attributes["data-placement-id"] = id.ToString();
                    if (widget.Geometry is { } g)
                        container.Attributes["style"] = $"grid-column: {(g.ColumnStart is { } c ? c.ToString(global::System.Globalization.CultureInfo.InvariantCulture) : "auto")} / span {g.ColumnSpan}; grid-row: {(g.RowStart is { } r ? r.ToString(global::System.Globalization.CultureInfo.InvariantCulture) : "auto")} / span {g.RowSpan};";
                    if (grid) container.InnerHtml.AppendHtml(GridLabel("Widget", widget.Key));
                    var instance = widget.PlacementId?.ToString() ?? "code-" + widget.PlacementIndex;
                    container.Attributes["data-widget-instance"] = instance;
                    var child = new ViewDataDictionary(ViewContext.ViewData)
                    {
                        [UiTargetIdentity.ScopeKey] = new UiRenderScope(screen.Key, Name, widget.Key, instance)
                    };
                    container.InnerHtml.AppendHtml(await html.PartialAsync(widget.PartialView, widget.Model, child));
                    if (widgetGrid is null) output.Content.AppendHtml(container);
                    else widgetGrid.InnerHtml.AppendHtml(container);
                }
                catch (Exception exception) { UiDiagnostics.Failed(rendering, exception); throw; }
            }
            if (widgetGrid is not null) output.Content.AppendHtml(widgetGrid);
        }
        catch (Exception exception) { UiDiagnostics.Failed(region, exception); throw; }
    }

    private static TagBuilder GridLabel(string kind, string key)
    {
        var label = new TagBuilder("span");
        label.AddCssClass("composition-grid-label");
        label.InnerHtml.Append(kind + " · " + key);
        return label;
    }
}
