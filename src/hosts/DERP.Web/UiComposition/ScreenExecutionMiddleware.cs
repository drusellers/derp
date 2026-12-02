using DERP.Web.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace DERP.Web.UiComposition;

public sealed class ScreenExecutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, DiagnosticAccess access, TraceCollector collector)
    {
        var screen = context.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>();
        if (screen is null) { await next(context); return; }
        if (HttpMethods.IsGet(context.Request.Method) && context.Request.Query.ContainsKey("debug")
            && access.Session(context, create: true) is { } owner
            && context.Features.Get<IHttpActivityFeature>()?.Activity is { } root
            && collector.Begin(root, owner, screen.Key))
        {
            context.Features.Set(new DiagnosticCapture(root.TraceId.ToHexString()));
            context.Response.Headers.CacheControl = "no-store";
        }
        using var execution = UiDiagnostics.Start("screen.execute", screen.Key);
        using (UiDiagnostics.Start("screen.resolve", screen.Key)) { }
        try { await next(context); }
        catch (Exception exception) { UiDiagnostics.Failed(execution, exception); throw; }
        finally
        {
            execution?.SetTag("http.response.status_code", context.Response.StatusCode);
            if (context.Response.StatusCode >= 400) execution?.SetStatus(global::System.Diagnostics.ActivityStatusCode.Error);
        }
    }
}
