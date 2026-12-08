using DERP.Web.Diagnostics;
using DERP.Data;
using Microsoft.AspNetCore.Http.Features;

namespace DERP.Web.UserInterfaceManagement;

public sealed class ScreenExecutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, DiagnosticAccess access, TraceCollector collector, RequestDataLoader? reads = null)
    {
        var screen = context.GetEndpoint()?.Metadata.GetMetadata<ScreenAttribute>();
        if (screen is null) { await next(context); return; }
        var debug = context.Request.Query.ContainsKey("debug");
        var grid = context.Request.Query.ContainsKey("grid");
        if (HttpMethods.IsGet(context.Request.Method) && (debug || grid)
            && access.Session(context, create: true) is { } owner)
        {
            context.Response.Headers.CacheControl = "no-store";
            if (grid) context.Features.Set(new CompositionGrid(screen.Key));
            if (debug && context.Features.Get<IHttpActivityFeature>()?.Activity is { } root
                && collector.Begin(root, owner, screen.Key))
                context.Features.Set(new DiagnosticCapture(root.TraceId.ToHexString()));
        }
        using var execution = UiDiagnostics.Start("screen.execute", screen.Key);
        using var sql = context.Features.Get<DiagnosticCapture>() is not null ? DbRequestDiagnostics.Begin() : null;
        using (UiDiagnostics.Start("screen.resolve", screen.Key)) { }
        try { await next(context); }
        catch (Exception exception) { UiDiagnostics.Failed(execution, exception); throw; }
        finally
        {
            // The reserved HTTP root retains totals even if the span budget drops screen/SQL spans.
            foreach (var target in new[] { execution, context.Features.Get<IHttpActivityFeature>()?.Activity })
            {
                if (sql is not null)
                {
                    var summary = sql.Snapshot();
                    target?.SetTag("sql.command_count", summary.CommandCount)
                        .SetTag("sql.duration_ms", summary.DurationMs).SetTag("sql.potential_duplicates", summary.PotentialDuplicates)
                        .SetTag("sql.failed_count", summary.FailedCount).SetTag("sql.cancelled_count", summary.CancelledCount)
                        .SetTag("sql.truncated", summary.Truncated).SetTag("sql.incomplete_count", summary.IncompleteCount);
                }
                if (reads is not null)
                {
                    var summary = reads.Snapshot();
                    target?.SetTag("data.cache_hits", summary.Hits).SetTag("data.cache_misses", summary.Misses)
                        .SetTag("data.cache_limit", summary.CapacityExceeded);
                }
            }
            execution?.SetTag("http.response.status_code", context.Response.StatusCode);
            if (context.Response.StatusCode >= 400) execution?.SetStatus(global::System.Diagnostics.ActivityStatusCode.Error);
        }
    }
}
