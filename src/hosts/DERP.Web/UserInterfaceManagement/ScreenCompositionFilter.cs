using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DERP.Web.UserInterfaceManagement;

/// <summary>Opt-in action-result preparation; views and regions perform no widget data retrieval.</summary>
public sealed class ScreenCompositionFilter(WidgetRegistry registry, ScreenComposer composer, ScreenTabSelector? tabs = null) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        var screen = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>();
        if (executed.Exception is not null || screen is null || executed.Result is not ViewResult view
            || view.Model is not { } model || view.StatusCode is >= 400 || context.HttpContext.Response.StatusCode >= 400
            || !registry.HasScreen(screen.Key)) return;
        SelectedScreenTabs? selected = null;
        if (tabs is not null)
        {
            var selection = await tabs.Select(screen.Key, model, context.HttpContext.Request, context.HttpContext.RequestAborted);
            if (selection.Error is { } status) { executed.Result = new StatusCodeResult(status); return; }
            selected = selection.Tabs;
            if (selected is not null) context.HttpContext.Features.Set(selected);
        }
        var composed = await composer.ComposeAsync(screen.Key, model, context.HttpContext.RequestAborted, selected?.Active);
        context.HttpContext.Features.Set(composed);
    }
}
