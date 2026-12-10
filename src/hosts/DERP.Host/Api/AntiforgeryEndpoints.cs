using Microsoft.AspNetCore.Antiforgery;

namespace DERP.Web.Api;

public static class AntiforgeryEndpoints
{
    public static void MapDerpAntiforgery(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api");
        api.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(ApiDocument<object>.Create(new { tokens.RequestToken, headerName = "X-CSRF-TOKEN" }));
        }).AsPlatformEndpoint("Browser antiforgery token exchange, not business data.");
    }
}
