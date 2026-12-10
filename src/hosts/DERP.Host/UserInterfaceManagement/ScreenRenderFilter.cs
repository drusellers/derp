using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace DERP.Web.UserInterfaceManagement;

public sealed class ScreenRenderFilter : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var screen = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>();
        if (screen is null || context.Result is not (ViewResult or Microsoft.AspNetCore.Mvc.RazorPages.PageResult)) { await next(); return; }
        using var activity = UiDiagnostics.Start("screen.render", screen.Key);
        try
        {
            var result = await next();
            if (result.Exception is { } error) UiDiagnostics.Failed(activity, error);
        }
        catch (Exception exception) { UiDiagnostics.Failed(activity, exception); throw; }
    }
}
