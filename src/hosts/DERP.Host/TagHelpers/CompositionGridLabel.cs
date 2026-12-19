using DERP.Web.Diagnostics;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DERP.Web.TagHelpers;

internal static class CompositionGridLabel
{
    public static bool IsEnabled(HttpContext? http, ScreenAttribute? screen) =>
        screen is not null && http?.Features.Get<CompositionGrid>()?.ScreenKey == screen.Key;

    public static TagBuilder Create(string kind, string key)
    {
        var label = new TagBuilder("span");
        label.AddCssClass("composition-grid-label");
        label.InnerHtml.Append(kind + " · " + key);
        return label;
    }
}
