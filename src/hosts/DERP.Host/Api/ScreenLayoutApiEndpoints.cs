using DERP.UserInterfaceManagement;

namespace DERP.Web.Api;

public static class ScreenLayoutApiEndpoints
{
    public static IEndpointRouteBuilder MapScreenLayoutApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/ui").WithTags("Screen layouts").WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint());
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/layouts/{id:guid}", async (Guid id, ScreenLayoutStore store, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await store.Get(id, ct))))
            .AsPlatformEndpoint("Authorized UI presentation configuration, not ERP business data.");
        api.MapGet("/screens/{screenKey}/layouts", async (string screenKey, int? limit, int? offset, ScreenLayoutStore store, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await store.List(screenKey, limit ?? 50, offset ?? 0, ct))))
            .AsPlatformEndpoint("Authorized UI layout discovery.");
        api.MapPut("/layouts/{id:guid}", async (Guid id, SaveScreenLayout request, ScreenLayoutStore store, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await store.Save(id, request, ct))))
            .AsPlatformEndpoint("Authorized, audited, antiforgery-protected global layout replacement.");
        api.MapGet("/screens/{screenKey}/roles/{roleKey}/layout", async (string screenKey, string roleKey, ScreenLayoutStore store, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await store.GetRoleOverride(screenKey, roleKey, ct))))
            .AsPlatformEndpoint("Authorized workspace-role layout assignment metadata; not IAM.");
        api.MapPut("/screens/{screenKey}/roles/{roleKey}/layout", async (string screenKey, string roleKey, SaveRoleLayoutOverride request, ScreenLayoutStore store, CancellationToken ct) =>
            Results.Ok(ApiDocument<object>.Create(await store.SaveRoleOverride(screenKey, roleKey, request, ct))))
            .AsPlatformEndpoint("Authorized, antiforgery/concurrency-protected presentation-role override; grants no business permissions.");
        return endpoints;
    }
}
