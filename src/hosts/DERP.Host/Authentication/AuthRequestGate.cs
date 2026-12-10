using System.Net;
using System.Security.Claims;
using DERP.IAM;
using DERP.Host.Runtime;
using Microsoft.AspNetCore.Antiforgery;
namespace DERP.Web.Authentication;

/// <summary>Default-deny request boundary independent of screen visibility and endpoint conventions.</summary>
public sealed class AuthRequestGate(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IEngineAuthenticationState state, RuntimeOptions runtime, IHostEnvironment environment)
    {
        var path = context.Request.Path;
        if (HealthPath(path) || path == "/error") { await next(context); return; }
        context.Response.Headers.CacheControl = "no-store";
        var authPage = runtime.Roles.Contains("ui") &&
            (path == "/authentication/setup" || path == "/authentication/login" || path == "/authentication/logout");
        var machine = !runtime.Roles.Contains("ui") || path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/openapi");
        if (!context.Request.IsHttps && !(environment.IsDevelopment() && LocalConnection(context)))
        {
            await Problem(context, 403, "https_required", "HTTPS is required outside loopback Development."); return;
        }
        if (path == "/authentication/setup" && !LocalSetup(context))
        {
            await Problem(context, 403, "local_setup_required", "Setup requires an actual local connection and authority."); return;
        }
        EngineAuthenticationState current;
        try
        {
            if (context.Items.ContainsKey(BrowserAuthentication.Unavailable)) throw new TimeoutException();
            current = await state.State(context.RequestAborted);
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException)
        {
            await Problem(context, 503, "authentication_unavailable", "Authentication storage is unavailable."); return;
        }
        if (current == EngineAuthenticationState.LegacyConflict)
        {
            await Problem(context, 503, "authentication_legacy_conflict", "Existing IAM history requires operator review; setup cannot adopt or reset it."); return;
        }
        if (current == EngineAuthenticationState.SetupRequired)
        {
            if (authPage && path == "/authentication/setup") { await next(context); return; }
            if (!machine && HttpMethods.IsGet(context.Request.Method)) context.Response.Redirect("/authentication/setup");
            else await Problem(context, 503, "engine_setup_required", "Initialize the engine before operational access.",
                runtime.Roles.Contains("ui") ? "/authentication/setup" : null);
            return;
        }
        if (path.StartsWithSegments("/mcp"))
        {
            // Program's trusted-local non-browser transport check runs before this gate.
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("derp:actor", "trusted-local-mcp")], "trusted-local-mcp"));
            await next(context); return;
        }
        if (authPage) { await next(context); return; }
        if (context.User.Identity?.IsAuthenticated != true)
        {
            if (!machine && HttpMethods.IsGet(context.Request.Method))
                context.Response.Redirect("/authentication/login?returnUrl=" + Uri.EscapeDataString(context.Request.PathBase + context.Request.Path + context.Request.QueryString));
            else await Problem(context, 401, "login_required", "Login is required.");
            return;
        }
        if (path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
        {
            try { await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException)
            { await Problem(context, 400, "antiforgery_required", "A valid antiforgery token is required."); return; }
        }
        await next(context);
    }
    public static bool HealthPath(PathString path) => path == "/livez" || path == "/readyz" || path == "/healthz"
        || path == "/health" || path == "/health/live" || path == "/health/ready";

    public static bool LocalConnection(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip) &&
        context.Request.Host.Host.Trim('[', ']').ToLowerInvariant() is "localhost" or "127.0.0.1" or "::1";

    public static bool LocalSetup(HttpContext context)
    {
        if (!LocalConnection(context)) return false;
        var site = context.Request.Headers["Sec-Fetch-Site"].ToString();
        if (site.Length > 0 && site is not ("same-origin" or "none")) return false;
        var origin = context.Request.Headers.Origin.ToString();
        return origin.Length == 0 || Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            && string.Equals(uri.GetLeftPart(UriPartial.Authority), context.Request.Scheme + "://" + context.Request.Host, StringComparison.OrdinalIgnoreCase);
    }
    public static Task Problem(HttpContext context, int status, string code, string title, string? setupPath = null) =>
        Results.Problem(statusCode: status, title: title, type: "urn:derp:problem:" + code,
            extensions: new Dictionary<string, object?> { ["code"] = code, ["setupPath"] = setupPath }).ExecuteAsync(context);
}
