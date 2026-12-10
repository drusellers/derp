namespace DERP.Web.Api;

public static class UiCapabilityApiEndpoints
{
    public static IEndpointRouteBuilder MapUiCapabilityApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/ui/capabilities").WithTags("UI capabilities").WithMetadata(new DERP.Host.Runtime.Api.UiRuntimeEndpoint());
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        api.AddEndpointFilter<OperationHttpFilter>();
        api.MapGet("/", async (UiCapabilityQueries queries, CancellationToken ct, string? search = null, string? kind = null,
            string? module = null, string? context = null, UiAdoption? adoption = null, int limit = 50, int offset = 0) =>
            Results.Ok(ApiDocument<UiCapabilitySnapshot>.Create(await queries.ListAsync(new(search, kind, module, context, adoption, limit, offset), ct))))
            .WithMetadata(new DERP.Abstractions.Modules.ModuleOperationAdapterMetadata("DERP.UserInterfaceManagement", "ui.capabilities.list"))
            .WithName("ListUiCapabilities").WithSummary("Inspect code-owned UI definitions; no business data or operation execution.")
            .AsPlatformEndpoint("Authorized UI registry inspection, not business data.");
        api.MapGet("/{kind}/{key}", async (string kind, string key, UiCapabilityQueries queries, CancellationToken ct) =>
            Results.Ok(ApiDocument<UiCapabilitySummary>.Create(await queries.GetAsync(kind, key, ct))))
            .WithMetadata(new DERP.Abstractions.Modules.ModuleOperationAdapterMetadata("DERP.UserInterfaceManagement", "ui.capabilities.get"))
            .WithName("GetUiCapability").WithSummary("Inspect a UI definition, its schemas, requirements and related capabilities.")
            .AsPlatformEndpoint("Authorized UI definition inspection.");
        api.MapPost("/resolve", async (ScreenAddress request, ScreenAddressResolver resolver, CancellationToken ct) =>
            Results.Ok(ApiDocument<ScreenAddressResult>.Create(await resolver.ResolveAsync(request, ct))))
            .WithMetadata(new DERP.Abstractions.Modules.ModuleOperationAdapterMetadata("DERP.UserInterfaceManagement", "ui.addresses.resolve"))
            .WithName("ResolveUiAddress").WithSummary("Resolve an authorized semantic UI address. Read-only; HTTP antiforgery is required.")
            .AsPlatformEndpoint("Read-only authorized navigation/context check; no rendering or business data export.");
        return endpoints;
    }
}
